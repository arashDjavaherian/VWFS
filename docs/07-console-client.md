# Lektion 7 – Bygg konsolklienten (MSAL.NET + PKCE)

**Mål:** logga in användaren interaktivt, cacha och förnya tokens samt anropa Middle API.

Referenskod: [`src/Poc.Client`](../src/Poc.Client)

## Steg

### 7.1 Skapa projektet
```powershell
dotnet new console -n Poc.Client -o src\Poc.Client
dotnet sln add src\Poc.Client
dotnet add src\Poc.Client package Microsoft.Identity.Client
dotnet add src\Poc.Client package Microsoft.Extensions.Configuration.Json
dotnet add src\Poc.Client package Microsoft.Extensions.Configuration.Binder
```
Lägg till i `.csproj` så att konfigurationen kopieras vid build:
```xml
<ItemGroup>
  <None Update="appsettings*.json" CopyToOutputDirectory="PreserveNewest" />
</ItemGroup>
```

### 7.2 Konfiguration: `appsettings.json`
```json
{
  "Client": {
    "TenantId": "<TENANT_ID>",
    "ClientId": "<CLIENT_APP_CLIENT_ID>",
    "RedirectUri": "http://localhost",
    "Scopes": [ "api://<MIDDLE_API_CLIENT_ID>/access_as_user" ]
  },
  "MiddleApi": { "BaseUrl": "http://localhost:5101/" }
}
```
> Client ID och tenant ID är inte hemligheter, men vill du inte checka in dina värden kan du lägga dem i `appsettings.local.json`. Referenskoden läser den filen om den finns, och den är git-ignorerad.

### 7.3 Koden
**Bygg en `PublicClientApplication`:**
```csharp
var pca = PublicClientApplicationBuilder
    .Create(clientId)
    .WithAuthority(AzureCloudInstance.AzurePublic, tenantId)
    .WithRedirectUri("http://localhost")
    .Build();
```

**Hämta token: först tyst, annars interaktivt:**
```csharp
var account = (await pca.GetAccountsAsync()).FirstOrDefault();
try
{
    result = await pca.AcquireTokenSilent(scopes, account).ExecuteAsync();
}
catch (MsalUiRequiredException)
{
    result = await pca.AcquireTokenInteractive(scopes).ExecuteAsync();  // ← Auth Code + PKCE
}
```

**Anropa API:et:**
```csharp
request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", result.AccessToken);
```

| MSAL-anrop | Vad som händer under huven |
|---|---|
| `AcquireTokenInteractive` | Skapar `code_verifier`/`code_challenge`, öppnar webbläsaren mot `/authorize`, lyssnar på `http://localhost:<port>` och löser in koden med verifier mot `/token` |
| `AcquireTokenSilent` | Returnerar cachad access token, eller använder refresh token för en ny (inget UI) |
| `MsalUiRequiredException` | Refresh token saknas eller har gått ut, eller så krävs consent eller MFA |
| `RemoveAsync(account)` | Tar bort kontot ur den lokala cachen. Det loggar *inte* ut från Entra-sessionen i webbläsaren. |

> Cachen ligger i minnet, så du måste logga in igen efter omstart. För persistent cache på desktop finns `Microsoft.Identity.Client.Extensions.Msal` (krypterad med DPAPI på Windows).

Referensklienten har dessutom en meny, avkodning av JWT-payload (endast för lärande, ingen validering) och utskrift av `WWW-Authenticate` vid fel. Se [Program.cs](../src/Poc.Client/Program.cs).

### 7.4 Första körningen
```powershell
dotnet run --project src\Poc.Client
```
Välj **1**. Webbläsaren öppnas. Logga in och ge eventuellt consent. Fliken visar "Authentication complete". Gå tillbaka till konsolen. Välj **2** för att se claims.

## Kontroll
I claims ska du se:
- `aud` = Middle API client ID
- `azp` = Client app client ID
- `scp` = `access_as_user`
- `roles` **saknas** än så länge, eftersom du inte har tilldelat några roller (lektion 8).

Välj **3** (`/api/whoami`): 200 OK. Välj **4** (`/api/reader`): **403** eftersom du saknar roll. Det är rätt!

## Kontrollfrågor
1. Var i koden syns PKCE?
2. Varför ska du alltid försöka med `AcquireTokenSilent` först?

<details><summary>Svar</summary>

1. Ingenstans. MSAL sköter det helt i `AcquireTokenInteractive`. (Vill du se det: kör Fiddler eller titta på URL:en i webbläsaren och leta efter `code_challenge` och `code_challenge_method=S256`.)
2. Det undviker onödiga inloggningsdialoger, använder cache och refresh tokens och är snabbare.
</details>

➡️ Nästa: [Lektion 8 – Tilldela roller och testa hela kedjan](08-tilldela-roller-och-testa.md)
