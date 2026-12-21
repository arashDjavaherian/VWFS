# Lektion 5 – Bygg Middle API med On-Behalf-Of

**Mål:** ett API som validerar token, kontrollerar scope och roller samt anropar Downstream API med en OBO-token.

Referenskod: [`src/Poc.MiddleApi`](../src/Poc.MiddleApi)

## Steg

### 5.1 Skapa projektet
```powershell
dotnet new web -n Poc.MiddleApi -o src\Poc.MiddleApi
dotnet sln add src\Poc.MiddleApi
dotnet add src\Poc.MiddleApi package Microsoft.Identity.Web
dotnet add src\Poc.MiddleApi package Microsoft.Identity.Web.DownstreamApi
```
Port: `http://localhost:5101` i `launchSettings.json` (som i lektion 3).

### 5.2 Konfiguration: `appsettings.json`
```json
{
  "AzureAd": {
    "Instance": "https://login.microsoftonline.com/",
    "TenantId": "<TENANT_ID>",
    "ClientId": "<MIDDLE_API_CLIENT_ID>",
    "Audience": "api://<MIDDLE_API_CLIENT_ID>",
    "ClientCredentials": [
      { "SourceType": "ClientSecret", "ClientSecret": "lagras i user-secrets" }
    ]
  },
  "DownstreamApi": {
    "BaseUrl": "http://localhost:5102/",
    "Scopes": [ "api://<DOWNSTREAM_API_CLIENT_ID>/access_as_user" ]
  }
}
```

### 5.3 Secret i user-secrets (aldrig i repot)
```powershell
dotnet user-secrets init --project src\Poc.MiddleApi
dotnet user-secrets set "AzureAd:ClientCredentials:0:ClientSecret" "<DIN_SECRET>" --project src\Poc.MiddleApi
dotnet user-secrets list --project src\Poc.MiddleApi
```
User-secrets lagras i `%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json`, utanför repot, och laddas automatiskt när `ASPNETCORE_ENVIRONMENT=Development`. Nyckeln `ClientCredentials:0:ClientSecret` skriver över element 0 i arrayen i `appsettings.json`.

### 5.4 Koden: `Program.cs`
Byggstenarna:

```csharp
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("AzureAd"))
        .EnableTokenAcquisitionToCallDownstreamApi()      // ← aktiverar OBO
            .AddDownstreamApi("DownstreamApi", builder.Configuration.GetSection("DownstreamApi"))
            .AddInMemoryTokenCaches();                     // ← cachar OBO-tokens
```

Policys som i lektion 3, men med `Middle.Reader` och `Middle.Writer`. Endpoints:

| Endpoint | Policy | Gör |
|---|---|---|
| `GET /api/whoami` | bara scope | Returnerar claims |
| `GET /api/reader` | `Middle.Reader` eller `Middle.Writer` | |
| `POST /api/writer` | `Middle.Writer` | |
| `GET /api/downstream` | Reader | OBO och sedan `GET /api/data` |
| `POST /api/downstream-write` | Writer | OBO och sedan `POST /api/data` |

OBO-anropet:
```csharp
using var response = await downstream.CallApiForUserAsync(
    "DownstreamApi",
    options => { options.HttpMethod = "GET"; options.RelativePath = "api/data"; },
    user);
```
`CallApiForUserAsync` gör följande:
1. Plockar ut den inkommande användartoken från requesten.
2. Letar i token-cachen efter en giltig token för `(användare, downstream-scopes)`.
3. Om ingen finns gör den OBO-anropet till Entra (`grant_type=jwt-bearer`) med middle-API:ets secret.
4. Anropar Downstream med `Authorization: Bearer <ny token>`.

Felhantering (se [Program.cs](../src/Poc.MiddleApi/Program.cs)):
- `MicrosoftIdentityWebChallengeUserException`: användaren måste interagera (consent, MFA eller Conditional Access). Returnera 403 eller en claims challenge.
- `MsalServiceException`: till exempel fel secret (`AADSTS7000215`) eller fel scope (`AADSTS70011`/`AADSTS500011`).

> **Vill du se den rå varianten?** Med `ITokenAcquisition` kan du hämta själva token-strängen och anropa med en egen `HttpClient`:
> ```csharp
> var token = await tokenAcquisition.GetAccessTokenForUserAsync(new[] { "api://<downstream>/access_as_user" }, user: user);
> ```
> Det är lärorikt att logga den och klistra in den på jwt.ms. Gör det aldrig i produktion.

### 5.5 Kör båda API:erna
```powershell
dotnet run --project src\Poc.DownstreamApi   # terminal 1
dotnet run --project src\Poc.MiddleApi       # terminal 2
curl.exe -i http://localhost:5101/api/whoami # förvänta 401
```

## Kontroll
- Båda API:erna startar utan fel.
- `/api/whoami` och `/api/downstream` utan token ger 401.
- `dotnet user-secrets list` visar din secret (och den finns *inte* i `git status`).

## Kontrollfrågor
1. Varför används en token-cache i Middle API?
2. Vad händer om du sätter Downstream-scopet till `api://<downstream>/.default` i stället för `access_as_user`?

<details><summary>Svar</summary>

1. Utan cache gör varje request ett anrop till Entra, vilket ger latens och risk för throttling. OBO-token kan återanvändas tills den nästan gått ut.
2. `.default` betyder "alla delegerade permissions som är konfigurerade och consentade för Middle på Downstream". Det fungerar också, och är vanligt vid OBO, eftersom det bara ger det som redan godkänts i portalen.
</details>

➡️ Nästa: [Lektion 6 – App registration för klienten](06-appreg-client.md)
