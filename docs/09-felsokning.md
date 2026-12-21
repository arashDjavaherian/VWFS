# Lektion 9 – Felsökning

## Först: var uppstår felet?

| Symptom | Var | Läs |
|---|---|---|
| Felsida i webbläsaren vid inloggning | Entra (klientens app reg) | AADSTS-koden i URL:en eller på sidan |
| `MSAL-fel:` i konsolen | Klient och Entra | `ErrorCode` |
| `401` från API | Tokenvalidering i API:et | API-loggen och `WWW-Authenticate`-headern |
| `403` från API | Auktorisering (scope eller roll) | Claims i token (meny 2 eller jwt.ms) |
| `502`/`403` med `OBO misslyckades` | OBO-anropet från Middle | `detail` i svaret (AADSTS-kod) |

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
| **AADSTS50076 / 50079** | MFA krävs (Conditional Access) | Vid OBO: claims challenge, se lektion 10 |
| **AADSTS700016** | Appen hittades inte | Fel `ClientId` eller fel `TenantId` |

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

➡️ Nästa: [Lektion 10 – Produktion och fördjupning](10-produktion-och-fordjupning.md)
