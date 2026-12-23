# Lektion 9 – Felsökning

## Först: var uppstår felet?

| Symptom | Var | Läs |
|---|---|---|
| Felsida i webbläsaren vid inloggning | Entra (klientens app reg) | AADSTS-koden i URL:en eller på sidan |
| `MSAL-fel:` i konsolen | Klient och Entra | `ErrorCode` |
| `401` från API | Tokenvalidering i API:et | API-loggen och `WWW-Authenticate`-headern |
| `403` från API | Auktorisering (scope eller roll) | Claims i token (meny 2 eller jwt.ms) |
| `502`/`403` med `OBO misslyckades` | OBO-anropet från Middle | `detail` i svaret (AADSTS-kod) |
| `502`/`503` från `/api/notes` | Middle API → Cosmos DB (appens identitet) | `title` och `detail` i svaret, se [Azure](#azure-managed-identity-och-cosmos-db) |

> Slå upp valfri kod på `https://login.microsoftonline.com/error?code=<nummer>`.

## Vanliga AADSTS-fel

| Kod | Betydelse | Åtgärd |
|---|---|---|
| **AADSTS50011** | Redirect URI matchar inte | `poc-client` → Authentication: `http://localhost` under *Mobile and desktop* |
| **AADSTS65001** | Consent saknas | Grant admin consent på `poc-client` (för middle) och `poc-middle-api` (för downstream), eller `knownClientApplications` |
| **AADSTS500011** | Resursen hittades inte i tenanten | Fel `api://…` i scopes, Application ID URI är inte satt, eller fel tenant |
| **AADSTS70011** | Ogiltigt scope | Kontrollera stavning: `api://<id>/access_as_user` |
| **AADSTS90009** | En app begär token för sig själv via client ID | Använd `api://<id>/…`, inte bara GUID |
| **AADSTS7000215** | Fel client secret | Du har förmodligen klistrat in *Secret ID* i stället för *Value*, eller så har secret gått ut |
| **AADSTS7000218** | Body saknar `client_secret`/`client_assertion` | Middle saknar secret: kör `dotnet user-secrets list`. Kontrollera också att `ASPNETCORE_ENVIRONMENT=Development`. |
| **AADSTS50013** | Assertion är ogiltig (vid OBO) | Den inkommande token har fel `aud`. Klienten begärde fel scope. |
| **AADSTS50105** | Användaren är inte tilldelad appen | *Assignment required = Yes* utan tilldelning. Tilldela användaren eller sätt No. |
| **AADSTS50076 / 50079** | MFA krävs (Conditional Access) | Vid OBO: claims challenge, se lektion 12 |
| **AADSTS700016** | Appen hittades inte | Fel `ClientId` eller fel `TenantId` |
| **AADSTS70021** / **AADSTS700211** | Ingen matchande federated identity record (OBO i Azure) | Federated credential saknas på `poc-middle-api`, eller pekar på fel identitet. Subject ska vara den managed identityns **principal ID** (lektion 11.6). |

## 401: tokenvalidering

Titta i API-loggen (`Microsoft.AspNetCore.Authentication` på Information-nivå):

| Logg/fel | Orsak |
|---|---|
| `IDX10214: Audience validation failed` | `aud` ≠ `ClientId`/`Audience`. Klienten begärde scope för fel API, eller fel ID i appsettings. |
| `IDX10205: Issuer validation failed` | Token från annan tenant, eller fel `TenantId` |
| `IDX10223: Lifetime validation failed` | Token har gått ut |
| `IDX10503`/`IDX10511` signaturfel | Token är inte utfärdad av Entra, eller är manipulerad |
| `WWW-Authenticate: Bearer error="invalid_token"` | Samma som ovan, visas i klienten |

## 403: auktorisering

1. Visa claims (meny 2 eller jwt.ms).
2. Saknas `scp`? Klienten fick en token utan scope, eller med fel scope.
3. Saknas `roles`? Ingen tilldelning, eller en **gammal token** (logga ut och in), eller så tilldelade du rollen på fel app (Middle eller Downstream).
4. `roles` finns men 403? Kontrollera skiftläge och stavning mellan rollens Value och `RequireRole(...)`.
5. Meddelandet `IDW10201: Neither scope nor role claim was found` kommer från `[RequiredScope]`/`VerifyUserHasAnyAcceptedScope`.

## Övrigt

- **"No connection could be made"** i klienten: Middle API körs inte (port 5101).
- **500 från `/api/downstream`**: Downstream körs inte (port 5102). Kontrollera Middle API-loggen efter `HttpRequestException`.
- **502 med `OBO misslyckades`**: Entra nekade OBO-anropet. Läs AADSTS-koden i `detail`.
- **Webbläsaren öppnas inte**: MSAL behöver en systemwebbläsare. På server eller i headless-miljö: använd device code flow (`AcquireTokenWithDeviceCode`, kräver *Allow public client flows = Yes*).
- **v1-token trots allt** (`ver: 1.0`, `appid` i stället för `azp`): du har inte satt `requestedAccessTokenVersion: 2` på *API:ets* app reg (lektion 2.2).

## Azure: managed identity och Cosmos DB

| Symptom | Orsak | Åtgärd |
|---|---|---|
| **502** `Cosmos DB nekade appens identitet`, `detail` innehåller *does not have required RBAC permissions* | Identiteten saknar data plane-roll | Kontrollera med `az cosmosdb sql role assignment list`. Vanliga misstag: rollen tilldelades under **Access control (IAM)** (fel system, lektion 10.0), **client ID** användes i stället för **principal ID**, eller fel scope. Det kan ta några minuter innan en ny tilldelning gäller. |
| Samma 502 lokalt men inte i Azure (eller tvärtom) | Lokalt är det *ditt* konto som anropar, i Azure den managed identityn | Ge rätt identitet rollen. Loggen visar vilken credential som används. |
| **502** med action `…/items/create` men läsning fungerar | Identiteten har *Data Reader*, inte *Data Contributor* | Tilldela `00000000-0000-0000-0000-000000000002` |
| **502** `Kunde inte hämta token för Cosmos DB` lokalt | Inte inloggad, eller inloggad i fel tenant | `az login --tenant <TENANT_ID>`, eller logga in i Visual Studio med rätt konto |
| **502** `Kunde inte hämta token för Cosmos DB` i Azure, `ManagedIdentityCredential` i `detail` | Identiteten är inte kopplad till appen, eller fel client ID i `Cosmos__ManagedIdentityClientId` | **Identity → User assigned** på web appen, och jämför client ID med identitetens Overview |
| **503** `Cosmos DB är inte konfigurerat` | `Cosmos:Endpoint` saknas | Sätt endpoint i `appsettings.json` (lokalt) eller app setting `Cosmos__Endpoint` (Azure) |
| **403** vid `CreateDatabaseIfNotExistsAsync`/`CreateContainerIfNotExistsAsync` | Att skapa databaser och containrar är control plane. Data Contributor räcker inte, och kontot blockerar metadataskrivningar via data plane. | Skapa dem i infrastrukturen (lektion 10) |
| **401** *Local Authorization is disabled* | Någon försöker använda kontots nyckel | Avsett beteende. Använd en Entra-token (`TokenCredential`). |
| OBO (6, 7) fungerar lokalt men inte i Azure | Federated credential saknas eller är fel | Se AADSTS70021/700211 ovan |
| Appen startar inte (*Application Error*, 500.30) | Fel runtime stack, eller saknade filer i zip | **Log stream** på appen. Runtime ska vara **.NET 11** på Linux, och zip-filen ska innehålla innehållet i `publish\…`, inte mappen själv. |
| `az webapp deploy` ger 401/403 | Basic auth är av och din Entra-identitet saknar behörighet på appen | `az login` med ett konto som har *Contributor* (eller *Website Contributor*) på appen |

➡️ Nästa: [Lektion 10 – Azure-resurser: managed identity, Cosmos DB och App Service](10-azure-resurser.md)
