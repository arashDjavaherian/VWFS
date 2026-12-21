# Lektion 10 – Från POC till produktion, fördjupning och städning

## 10.1 Ersätt client secret

| Alternativ | När | Konfiguration i Microsoft.Identity.Web |
|---|---|---|
| **Managed identity + Federated identity credential (FIC)** | API:et körs i Azure (App Service, Container Apps, AKS). **Bäst**, inga hemligheter alls. | `"SourceType": "SignedAssertionFromManagedIdentity"` |
| **Certifikat i Key Vault** | Utanför Azure eller om FIC inte går | `"SourceType": "KeyVault", "KeyVaultUrl": ..., "KeyVaultCertificateName": ...` |
| Client secret | Endast POC och dev | `"SourceType": "ClientSecret"` |

## 10.2 Token-cache
`AddInMemoryTokenCaches()` fungerar för en instans. Med flera instanser: `AddDistributedTokenCaches()` med Redis eller SQL, så att OBO-tokens delas och du slipper onödiga anrop till Entra.

## 10.3 Conditional Access och claims challenge vid OBO
Om Downstream skyddas av en CA-policy (till exempel MFA) som Middle inte omfattas av misslyckas OBO med `MsalUiRequiredException` som innehåller en *claims challenge*. Rätt mönster:
1. Middle returnerar **401** med `WWW-Authenticate: Bearer error="insufficient_claims", claims="<base64>"`.
2. Klienten läser `claims` och anropar `AcquireTokenInteractive(...).WithClaims(claims)`.
3. Användaren gör MFA, och klienten försöker igen.

Microsoft.Identity.Web har stöd för det via `MicrosoftIdentityWebChallengeUserException` och `[AuthorizeForScopes]` (webbappar). I ett API bygger du WWW-Authenticate-svaret själv.

**Continuous Access Evaluation (CAE)** gör att tokens kan återkallas i nära realtid och kräver att klienten hanterar claims challenges. Läs mer: *"How to use Continuous Access Evaluation enabled APIs in your applications"*.

## 10.4 Roller: grupper, app-only och skalning
- **Gruppbaserade roller:** tilldela grupper i Enterprise apps (P1/P2). Det är bättre än `groups`-claimet, som har en gräns på cirka 200 grupper och kan ge "overage".
- **App-only (client credentials):** skapa en roll med *Allowed member types = Applications*, ge en daemon-app den rollen (API permissions → Application permissions + admin consent). Token har `roles` men inget `scp`. Skilj på fallen i koden med en policy som kräver att `scp` saknas och att rollen finns, eller kontrollera `idtyp = app` (optional claim).
- **Auktorisering i flera lager:** API:et kontrollerar roller för grov behörighet. Behörighet på objektnivå (till exempel "får redigera *denna* order") gör du i affärslogiken med `oid` som användarnyckel.

## 10.5 Övrigt för produktion
- **HTTPS överallt**, eller mTLS internt.
- Validera `tid` om API:et görs multi-tenant (`TenantId: "organizations"` kräver egen issuer-kontroll).
- Logga aldrig tokens. Undvik PII-loggning (`enablePiiLogging: false`).
- Sätt **Assignment required = Yes** om bara tilldelade användare ska få logga in.
- Korta giltighetstider på secrets, larm på utgångsdatum, och helst inga secrets alls (10.1).
- Infrastruktur som kod för app registrations: Microsoft Graph Bicep-tillägget eller Terraform `azuread`-providern, så att samma uppsättning går att återskapa.
- För en SPA i stället för en konsolapp: plattformen **Single-page application** och MSAL.js (`@azure/msal-browser`/`msal-react`). PKCE och CORS hanteras då av Entra för SPA-plattformen.

## 10.6 Fördjupningsövningar
1. Byt Middle API:s secret mot ett självsignerat certifikat (`New-SelfSignedCertificate`, ladda upp `.cer`, använd `"SourceType": "StoreWithThumbprint"`).
2. Lägg till Microsoft Graph som andra nedströms-API (`/me`) med scope `User.Read`. OBO fungerar på samma sätt.
3. Skapa en daemon-app med client credentials och app-rollen `Downstream.Reader` (Applications) som anropar Downstream direkt.
4. Lägg till persistent token-cache i klienten (`Microsoft.Identity.Client.Extensions.Msal`).
5. Bygg om klienten som en React-SPA med `msal-react` och jämför med konsolvarianten.

## 10.7 Städa upp
När du är klar:
1. **App registrations** → ta bort `poc-client`, `poc-middle-api` och `poc-downstream-api`. Enterprise apps och rolltilldelningar tas bort automatiskt. Raderade appar kan återställas i 30 dagar under *Deleted applications*.
2. Ta bort lokala user-secrets: `dotnet user-secrets clear --project src\Poc.MiddleApi`

## Referenser
- Microsoft identity platform: Authorization code flow – learn.microsoft.com/entra/identity-platform/v2-oauth2-auth-code-flow
- On-Behalf-Of flow – learn.microsoft.com/entra/identity-platform/v2-oauth2-on-behalf-of-flow
- Add app roles and get them from a token – learn.microsoft.com/entra/identity-platform/howto-add-app-roles-in-apps
- Access token claims reference – learn.microsoft.com/entra/identity-platform/access-token-claims-reference
- Microsoft.Identity.Web wiki – github.com/AzureAD/microsoft-identity-web/wiki
- MSAL.NET: Acquire tokens interactively – learn.microsoft.com/entra/msal/dotnet/acquiring-tokens/desktop-mobile/acquiring-tokens-interactively

⬅️ Tillbaka till [README](../README.md)
