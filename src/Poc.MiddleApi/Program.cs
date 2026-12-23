using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Azure.Cosmos;
using Microsoft.Identity.Abstractions;
using Microsoft.Identity.Client;
using Microsoft.Identity.Web;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("AzureAd"))
        // Gör att API:et kan växla in användarens token mot en ny token (On-Behalf-Of).
        .EnableTokenAcquisitionToCallDownstreamApi()
            // Registrerar IDownstreamApi med konfigurationen "DownstreamApi" (BaseUrl + Scopes).
            .AddDownstreamApi("DownstreamApi", builder.Configuration.GetSection("DownstreamApi"))
            // POC: cache i minnet. I produktion: distribuerad cache (Redis/SQL).
            .AddInMemoryTokenCaches();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AccessAsUser", p => p.RequireScope("access_as_user"));
    options.AddPolicy("Reader", p => p.RequireScope("access_as_user").RequireRole("Middle.Reader", "Middle.Writer"));
    options.AddPolicy("Writer", p => p.RequireScope("access_as_user").RequireRole("Middle.Writer"));
});

// Cosmos DB is called with the APP's own identity, not the user's token (compare with OBO above).
// In Azure that is the user-assigned managed identity, locally it is the developer's own login.
builder.Services.AddSingleton(sp =>
    NotesStore.Create(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<ILogger<NotesStore>>()));

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => "Poc.MiddleApi kör. Endpoints: /api/whoami, /api/reader, /api/writer (POST), /api/downstream, /api/downstream-write (POST), /api/notes (GET/POST).");

// Kräver bara scope, ingen roll. Bra för att se vad som finns i token.
app.MapGet("/api/whoami", (ClaimsPrincipal user) => Results.Ok(TokenInfo.From(user)))
    .RequireAuthorization("AccessAsUser");

app.MapGet("/api/reader", (ClaimsPrincipal user) => Results.Ok(new
{
    message = "Middle API: du har läsrättighet (Middle.Reader eller Middle.Writer)",
    roles = TokenInfo.Roles(user)
})).RequireAuthorization("Reader");

app.MapPost("/api/writer", (ClaimsPrincipal user) => Results.Ok(new
{
    message = "Middle API: du har skrivrättighet (Middle.Writer)",
    roles = TokenInfo.Roles(user)
})).RequireAuthorization("Writer");

// OBO: Middle API skickar användarens inkommande token till Entra och får en ny token för Downstream API.
app.MapGet("/api/downstream", (ClaimsPrincipal user, IDownstreamApi downstream) =>
        CallDownstream(user, downstream, HttpMethod.Get))
    .RequireAuthorization("Reader");

app.MapPost("/api/downstream-write", (ClaimsPrincipal user, IDownstreamApi downstream) =>
        CallDownstream(user, downstream, HttpMethod.Post))
    .RequireAuthorization("Writer");

// Two layers: the policy checks the USER's role, the managed identity's data role lets the APP into Cosmos.
app.MapGet("/api/notes", (ClaimsPrincipal user, NotesStore notes) =>
        CallCosmos(notes, async () => Results.Ok(await notes.ListAsync(user.GetObjectId()!))))
    .RequireAuthorization("Reader");

app.MapPost("/api/notes", (ClaimsPrincipal user, NoteRequest request, NotesStore notes) =>
    {
        if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > 500)
            return Task.FromResult(Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["text"] = ["Text is required (max 500 characters)."]
            }));

        return CallCosmos(notes, async () =>
        {
            var note = await notes.AddAsync(user.GetObjectId()!, request.Text);
            return Results.Created($"/api/notes/{note.Id}", note);
        });
    })
    .RequireAuthorization("Writer");

app.Run();

static async Task<IResult> CallCosmos(NotesStore notes, Func<Task<IResult>> action)
{
    if (!notes.IsConfigured)
        return Results.Problem(
            title: "Cosmos DB är inte konfigurerat",
            detail: "Sätt Cosmos:Endpoint i appsettings.json (se docs/11-middle-api-cosmos.md).",
            statusCode: StatusCodes.Status503ServiceUnavailable);

    try
    {
        return await action();
    }
    catch (Exception ex) when ((ex as AuthenticationFailedException ?? ex.InnerException as AuthenticationFailedException) is { } authEx)
    {
        // No token at all: no managed identity attached in Azure, or not logged in (az login) locally.
        return Results.Problem(
            title: "Kunde inte hämta token för Cosmos DB",
            detail: authEx.Message,
            statusCode: StatusCodes.Status502BadGateway);
    }
    catch (CosmosException ex) when (ex.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
    {
        // The USER passed our policy, but Cosmos rejected the APP identity. Typically a missing
        // data-plane role assignment (docs/10). 502, because the failure is between us and Cosmos.
        return Results.Problem(
            title: "Cosmos DB nekade appens identitet (saknar data plane-roll?)",
            detail: ex.Message,
            statusCode: StatusCodes.Status502BadGateway);
    }
}

static async Task<IResult> CallDownstream(ClaimsPrincipal user, IDownstreamApi downstream, HttpMethod method)
{
    try
    {
        using var response = await downstream.CallApiForUserAsync(
            "DownstreamApi",
            options =>
            {
                options.HttpMethod = method.Method;
                options.RelativePath = "api/data";
            },
            user);

        var body = await response.Content.ReadAsStringAsync();
        return Results.Ok(new
        {
            message = "Middle API anropade Downstream API via On-Behalf-Of",
            downstreamStatus = (int)response.StatusCode,
            downstreamBody = TryParseJson(body),
            middleTokenInfo = TokenInfo.From(user)
        });
    }
    catch (MicrosoftIdentityWebChallengeUserException ex)
    {
        // Händer t.ex. vid saknat samtycke (AADSTS65001) eller Conditional Access som kräver MFA.
        // I produktion returneras en claims challenge till klienten (se docs/10).
        return Results.Problem(
            title: "OBO misslyckades, användaren måste interagera (consent/MFA)",
            detail: $"{ex.MsalUiRequiredException?.ErrorCode}: {ex.MsalUiRequiredException?.Message}",
            statusCode: StatusCodes.Status403Forbidden);
    }
    catch (MsalServiceException ex)
    {
        return Results.Problem(
            title: "OBO misslyckades",
            detail: $"{ex.ErrorCode}: {ex.Message}",
            statusCode: StatusCodes.Status502BadGateway);
    }
}

static object TryParseJson(string body)
{
    try { return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone(); }
    catch { return body; }
}

static class TokenInfo
{
    // Beroende på claim-mappning kan app roles ligga som "roles" eller ClaimTypes.Role.
    public static string[] Roles(ClaimsPrincipal user) =>
        user.FindAll("roles").Concat(user.FindAll(ClaimTypes.Role)).Select(c => c.Value).Distinct().ToArray();

    public static object From(ClaimsPrincipal user) => new
    {
        name = user.FindFirstValue("name"),
        preferredUsername = user.FindFirstValue("preferred_username"),
        oid = user.GetObjectId(),
        tid = user.GetTenantId(),
        aud = user.FindFirstValue("aud"),
        azp = user.FindFirstValue("azp"),
        scp = user.FindFirstValue("http://schemas.microsoft.com/identity/claims/scope") ?? user.FindFirstValue("scp"),
        roles = Roles(user)
    };
}

record Note(string Id, string UserId, string Text, DateTimeOffset CreatedUtc);

record NoteRequest(string? Text);

sealed class NotesStore
{
    private readonly Container? container;

    private NotesStore(Container? container) => this.container = container;

    public bool IsConfigured => container is not null;

    public static NotesStore Create(IConfiguration config, ILogger<NotesStore> logger)
    {
        var endpoint = config["Cosmos:Endpoint"];
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            logger.LogWarning("Cosmos:Endpoint is not set, /api/notes returns 503");
            return new NotesStore(null);
        }

        // No account key anywhere: the client authenticates with an Entra token (key auth is disabled on the account).
        var client = new CosmosClient(endpoint, CreateCredential(config, logger), new CosmosClientOptions
        {
            // camelCase, so the C# property Id is stored as the "id" field Cosmos requires.
            UseSystemTextJsonSerializerWithOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        });

        return new NotesStore(client.GetContainer(config["Cosmos:DatabaseName"], config["Cosmos:ContainerName"]));
    }

    // Picks the credential explicitly so it is always clear WHICH identity talks to Cosmos.
    private static TokenCredential CreateCredential(IConfiguration config, ILogger logger)
    {
        var managedIdentityClientId = config["Cosmos:ManagedIdentityClientId"];
        if (!string.IsNullOrWhiteSpace(managedIdentityClientId))
        {
            // In Azure: the user-assigned managed identity attached to the App Service. It must be
            // selected by client ID, otherwise the SDK looks for a system-assigned identity instead.
            logger.LogInformation("Cosmos: using user-assigned managed identity {ClientId}", managedIdentityClientId);
            return new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(managedIdentityClientId));
        }

        // Locally there is no managed identity, so the developer's own login stands in for it.
        // That account needs the same Cosmos data role as the managed identity (docs/10).
        var tenantId = config["AzureAd:TenantId"];
        logger.LogInformation("Cosmos: no managed identity configured, using developer login (Azure CLI, Visual Studio)");
        return new ChainedTokenCredential(
            new AzureCliCredential(new AzureCliCredentialOptions { TenantId = tenantId }),
            new VisualStudioCredential(new VisualStudioCredentialOptions { TenantId = tenantId }));
    }

    public async Task<IReadOnlyList<Note>> ListAsync(string userId)
    {
        // Query a single partition: a user only ever sees the documents where userId = their oid.
        var query = new QueryDefinition("SELECT * FROM c ORDER BY c.createdUtc DESC");
        using var iterator = container!.GetItemQueryIterator<Note>(query,
            requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(userId) });

        var notes = new List<Note>();
        while (iterator.HasMoreResults)
            notes.AddRange(await iterator.ReadNextAsync());
        return notes;
    }

    public async Task<Note> AddAsync(string userId, string text)
    {
        // userId always comes from the token (oid), never from the request body.
        var note = new Note(Guid.NewGuid().ToString(), userId, text, DateTimeOffset.UtcNow);
        var response = await container!.CreateItemAsync(note, new PartitionKey(userId));
        return response.Resource;
    }
}
