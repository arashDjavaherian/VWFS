# Lektion 3 – Bygg Downstream API

**Mål:** ett ASP.NET Core-API som validerar Entra-tokens och kräver både scope och app role.

Referenskod: [`src/Poc.DownstreamApi`](../src/Poc.DownstreamApi)

## Steg

### 3.1 Skapa projektet
```powershell
mkdir C:\Users\<du>\source\repos\my-obo-poc; cd C:\Users\<du>\source\repos\my-obo-poc
dotnet new sln -n my-obo-poc
dotnet new web -n Poc.DownstreamApi -o src\Poc.DownstreamApi
dotnet sln add src\Poc.DownstreamApi
dotnet add src\Poc.DownstreamApi package Microsoft.Identity.Web
```

### 3.2 Fast port
I `src\Poc.DownstreamApi\Properties\launchSettings.json` behåller du bara profilen `http` och sätter
`"applicationUrl": "http://localhost:5102"` och `"launchBrowser": false`.

> POC:n använder http på localhost för att slippa dev-certifikat. I verkligheten är **https ett krav**, eftersom bearer tokens aldrig får skickas okrypterat.

### 3.3 Konfiguration: `appsettings.json`
```json
{
  "AzureAd": {
    "Instance": "https://login.microsoftonline.com/",
    "TenantId": "<TENANT_ID>",
    "ClientId": "<DOWNSTREAM_API_CLIENT_ID>",
    "Audience": "api://<DOWNSTREAM_API_CLIENT_ID>"
  }
}
```
- `ClientId` och `Audience`: Microsoft.Identity.Web accepterar `aud` som är antingen client ID (v2-tokens) eller `api://<id>` (v1-tokens).
- `TenantId` gör att endast tokens från din tenant accepteras (issuer-validering).
- Inga hemligheter behövs. Ett API som bara *validerar* tokens hämtar Entras publika signeringsnycklar från `https://login.microsoftonline.com/<tid>/v2.0/.well-known/openid-configuration`.

### 3.4 Koden: `Program.cs`
Skriv den själv först utifrån de här byggstenarna:

```csharp
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("AzureAd"));

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Reader", p => p.RequireScope("access_as_user")
                                     .RequireRole("Downstream.Reader", "Downstream.Writer"));
    options.AddPolicy("Writer", p => p.RequireScope("access_as_user")
                                     .RequireRole("Downstream.Writer"));
});
...
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/data", (ClaimsPrincipal user) => ...).RequireAuthorization("Reader");
app.MapPost("/api/data", (ClaimsPrincipal user) => ...).RequireAuthorization("Writer");
```

Låt endpointen returnera några claims (`name`, `oid`, `aud`, `azp`, `scp`, `roles`). Det är så du ser OBO "inifrån" i lektion 8. Jämför sedan med [Program.cs](../src/Poc.DownstreamApi/Program.cs).

**Vad gör vad?**
| Kod | Effekt |
|---|---|
| `AddMicrosoftIdentityWebApi` | JwtBearer + validering av signatur, `iss`, `aud`, `exp`. Sätter `RoleClaimType = "roles"`. |
| `RequireScope("access_as_user")` | Kräver att `scp` innehåller scopet, annars **403** |
| `RequireRole(...)` | Kräver minst en av rollerna i `roles`, annars **403** |
| Ingen eller ogiltig token | **401** med `WWW-Authenticate: Bearer` |

> **Alternativ med controllers:** `[Authorize(Roles = "Downstream.Reader")]` och `[RequiredScope("access_as_user")]` på actions ger samma resultat.

> **Tips:** en lucka som är lätt att missa är att ha `RequireRole` utan `RequireScope`. Då accepteras också app-only-tokens med samma roll, vilket kanske inte är meningen.

### 3.5 Kör och testa utan token
```powershell
dotnet run --project src\Poc.DownstreamApi
# i en annan terminal:
curl.exe -i http://localhost:5102/api/data
```

## Kontroll
- `GET /` ger 200.
- `GET /api/data` utan token ger **401** och headern `WWW-Authenticate: Bearer`.
- `curl.exe -i -H "Authorization: Bearer abc.def.ghi" http://localhost:5102/api/data` ger **401** (ogiltig token).

## Kontrollfrågor
1. Varför behöver API:et ingen client secret?
2. Vilken statuskod får en giltig token *utan* roll: 401 eller 403? Varför?

<details><summary>Svar</summary>

1. Det validerar bara tokens med Entras publika nycklar. En hemlighet behövs först när API:et själv ska *hämta* tokens (som Middle gör vid OBO).
2. **403**. Autentiseringen lyckades (vi vet vem du är), men auktoriseringen misslyckades (du får inte). 401 betyder att vi inte vet vem du är.
</details>

➡️ Nästa: [Lektion 4 – App registration för Middle API](04-appreg-middle.md)
