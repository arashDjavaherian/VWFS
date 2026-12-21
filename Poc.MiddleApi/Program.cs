using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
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

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => "Poc.MiddleApi kör. Endpoints: /api/whoami, /api/reader, /api/writer (POST), /api/downstream, /api/downstream-write (POST).");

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

app.Run();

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
