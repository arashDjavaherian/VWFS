# Entra ID POC: Auth Code + PKCE, App Roles och On-Behalf-Of (.NET)

En lärguide och en referensimplementation som visar hela kedjan:

**Konsolklient** (MSAL.NET, Auth Code + PKCE) → **Middle API** (scope och app roles) → **On-Behalf-Of** → **Downstream API** (scope och app roles)

och därefter Azure-resurssäkerhet: **Middle API** → **managed identity** → **Cosmos DB** (data plane-roller, inga nycklar), med båda API:erna i Azure App Service.

## Lektioner

| # | Lektion | Typ |
|---|---|---|
| 0 | [Översikt och förberedelser](docs/00-oversikt.md) | Läs |
| 1 | [Koncept: PKCE, tokens, scopes och roller, OBO](docs/01-koncept.md) | Läs |
| 2 | [App registration: Downstream API](docs/02-appreg-downstream.md) | Portal |
| 3 | [Bygg Downstream API](docs/03-downstream-api.md) | Kod |
| 4 | [App registration: Middle API](docs/04-appreg-middle.md) | Portal |
| 5 | [Bygg Middle API med OBO](docs/05-middle-api.md) | Kod |
| 6 | [App registration: klient](docs/06-appreg-client.md) | Portal |
| 7 | [Bygg konsolklienten](docs/07-console-client.md) | Kod |
| 8 | [Tilldela roller och testa hela kedjan](docs/08-tilldela-roller-och-testa.md) | Portal och test |
| 9 | [Felsökning](docs/09-felsokning.md) | Referens |
| 10 | [Azure-resurser: managed identity, Cosmos DB och App Service](docs/10-azure-resurser.md) | Portal eller Bicep |
| 11 | [Middle API mot Cosmos DB med managed identity](docs/11-middle-api-cosmos.md) | Kod, driftsättning och test |
| 12 | [Produktion, fördjupning och städning](docs/12-produktion-och-fordjupning.md) | Läs |

## Referenskod

| Projekt | Port | Beskrivning |
|---|---|---|
| [src/Poc.Client](src/Poc.Client) | – | Konsolapp med meny. Inloggning, visning av claims och anrop av endpoints. |
| [src/Poc.MiddleApi](src/Poc.MiddleApi) | 5101 | `/api/whoami`, `/api/reader`, `/api/writer`, `/api/downstream`, `/api/downstream-write`, `GET`/`POST /api/notes` (Cosmos DB) |
| [src/Poc.DownstreamApi](src/Poc.DownstreamApi) | 5102 | `GET`/`POST /api/data` |
| [infra/](infra) | – | Bicep för lektion 10: managed identity, Cosmos DB, data plane-roller och App Service |

## Snabbstart (om du redan gjort app registrations enligt lektion 2, 4, 6 och 8)

1. Ersätt platshållarna (`<TENANT_ID>`, `<..._CLIENT_ID>`) i:
   - `src/Poc.DownstreamApi/appsettings.json`
   - `src/Poc.MiddleApi/appsettings.json`
   - `src/Poc.Client/appsettings.json` (eller skapa en git-ignorerad `appsettings.local.json`)
2. Lägg Middle API:s secret i user-secrets:
   ```powershell
   dotnet user-secrets set "AzureAd:ClientCredentials:0:ClientSecret" "<SECRET>" --project src\Poc.MiddleApi
   ```
3. Kör i tre terminaler:
   ```powershell
   dotnet run --project src\Poc.DownstreamApi
   dotnet run --project src\Poc.MiddleApi
   dotnet run --project src\Poc.Client
   ```
4. Välj **1** i klienten för att logga in och testa sedan **2–8**. Val **10–11** (`/api/notes`) kräver Cosmos DB från lektion 10 och `Cosmos:Endpoint` i Middle API:s `appsettings.json`.

> Lokalt används http för enkelhetens skull. I produktion är https ett krav, se lektion 12.
