using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Identity.Web;

var builder = WebApplication.CreateBuilder(args);

// Validerar inkommande JWT: signatur (via Entra-metadata), issuer, audience (api://<downstream-id>) och livslängd.
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("AzureAd"));

builder.Services.AddAuthorization(options =>
{
    // Delegerad åtkomst: token måste innehålla scope "access_as_user" i claimet "scp".
    options.AddPolicy("AccessAsUser", p => p.RequireScope("access_as_user"));

    // App roles hamnar i claimet "roles". Microsoft.Identity.Web mappar det till ClaimTypes.Role.
    options.AddPolicy("Reader", p => p.RequireScope("access_as_user").RequireRole("Downstream.Reader", "Downstream.Writer"));
    options.AddPolicy("Writer", p => p.RequireScope("access_as_user").RequireRole("Downstream.Writer"));
});

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => "Poc.DownstreamApi kör. Anropa /api/data med en bearer token.");

app.MapGet("/api/data", (ClaimsPrincipal user) => Results.Ok(new
{
    message = "Hej från Downstream API (läsning)",
    tokenInfo = TokenInfo.From(user)
})).RequireAuthorization("Reader");

app.MapPost("/api/data", (ClaimsPrincipal user) => Results.Ok(new
{
    message = "Downstream API: skrivning tillåten",
    tokenInfo = TokenInfo.From(user)
})).RequireAuthorization("Writer");

app.Run();

static class TokenInfo
{
    public static object From(ClaimsPrincipal user) => new
    {
        name = user.FindFirstValue("name"),
        preferredUsername = user.FindFirstValue("preferred_username"),
        oid = user.GetObjectId(),
        // aud = vem token är utfärdad TILL, azp = vilken klient som begärde den (efter OBO: middle-api).
        aud = user.FindFirstValue("aud"),
        azp = user.FindFirstValue("azp"),
        scp = user.FindFirstValue("http://schemas.microsoft.com/identity/claims/scope") ?? user.FindFirstValue("scp"),
        // Beroende på claim-mappning kan app roles ligga som "roles" eller ClaimTypes.Role.
        roles = user.FindAll("roles").Concat(user.FindAll(ClaimTypes.Role)).Select(c => c.Value).Distinct().ToArray()
    };
}
