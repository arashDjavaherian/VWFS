# Lektion 0 – Översikt och förberedelser

## Vad du bygger

```
┌───────────────┐  1. Inloggning (Auth Code + PKCE)        ┌───────────────┐
│ Poc.Client    │ ───────────────────────────────────────► │  Entra ID     │
│ (konsol,      │ ◄─────── access token (aud = middle) ─── │  (login.      │
│ public client)│                                          │  microsoft-   │
└──────┬────────┘                                          │  online.com)  │
       │ 2. Bearer token                                   └──────▲────┬───┘
       ▼                                                          │    │
┌───────────────┐  3. OBO: "byt den här token mot en token  ──────┘    │
│ Poc.MiddleApi │     för downstream, för samma användare"             │
│ :5101         │ ◄──────── ny access token (aud = downstream) ────────┘
│ (confidential)│
└──────┬─────┬──┘  5. Lektion 10–11: Middle API som SIG SJÄLV
       │     │        (managed identity, ingen nyckel)   ┌──────────────────┐
       │     └─────────────────────────────────────────► │ Azure Cosmos DB  │
       │ 4. Bearer token (OBO)                           │ db poc / notes   │
       ▼                                                 └──────────────────┘
┌──────────────────┐
│ Poc.DownstreamApi│
│ :5102            │
└──────────────────┘
```

| Komponent | App registration | Roll i flödet |
|---|---|---|
| `Poc.Client` | `poc-client` | Loggar in användaren och begär scope `api://<middle>/access_as_user` |
| `Poc.MiddleApi` | `poc-middle-api` | Validerar token, kräver scope och app roles `Middle.*`, gör OBO |
| `Poc.DownstreamApi` | `poc-downstream-api` | Validerar OBO-token, kräver scope och app roles `Downstream.*` |
| Azure Cosmos DB *(lektion 10–11)* | – | Lagrar anteckningar. Middle API når den med en user-assigned managed identity och en data plane-roll, utan nycklar. |

Lektion 0–9 körs helt lokalt. I lektion 10–11 flyttar du API:erna till Azure App Service och lägger till Cosmos DB.

## Förkunskaper och verktyg

- **Entra-behörighet:** du ska kunna skapa app registrations och ge *admin consent*. Det kräver rollen Application Administrator, Cloud Application Administrator eller Global Administrator. Att tilldela användare app roles kräver att du äger enterprise-appen eller har någon av rollerna ovan.
- **Testanvändare:** gärna en extra användare utöver dig själv, så att du kan testa fallet "utan roll".
- **.NET SDK** (repot använder `net11.0`): `dotnet --list-sdks`
- **Webbläsare:** du använder [https://entra.microsoft.com](https://entra.microsoft.com) och [https://jwt.ms](https://jwt.ms) för att granska tokens.
- **Editor:** VS Code eller Visual Studio.
- **För lektion 10–11:** en Azure-prenumeration där du har rollen *Contributor* (minst på en resursgrupp), [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) lokalt eller Cloud Shell i portalen, och att du **äger** app registrationen `poc-middle-api` (för federated credential).

## Arbetssätt

Varje lektion består av:
- **Mål:** vad du ska förstå efteråt.
- **Steg:** det du gör själv.
- **Kontroll:** hur du vet att det fungerade.
- **Kontrollfrågor:** svaren står längst ner, men försök först själv.

Bygg din egen version i en separat mapp, till exempel `C:\Users\<du>\source\repos\my-obo-poc`. Jämför med referenskoden i [`src/`](../src) när du kör fast.

## Anteckningsblad

Under lektionerna samlar du ihop ett antal ID:n. Skriv upp dem här (eller i en lokal fil som du inte checkar in):

| Värde | Var du hittar det | Ditt värde |
|---|---|---|
| Tenant ID | App registration → Overview → Directory (tenant) ID | |
| Downstream API client ID | `poc-downstream-api` → Overview → Application (client) ID | |
| Middle API client ID | `poc-middle-api` → Overview | |
| Middle API client secret | `poc-middle-api` → Certificates & secrets (visas bara en gång!) | *(endast i user-secrets)* |
| Client app client ID | `poc-client` → Overview | |
| *Lektion 10–11:* | | |
| Subscription ID | Portal → Subscriptions | |
| Resource group | Du väljer, till exempel `rg-poc-mi` | |
| Managed identity **client ID** | `pocmi-middle-id` → Overview → Client ID. Används i **konfiguration**. | |
| Managed identity **principal ID** | `pocmi-middle-id` → Overview → Object (principal) ID. Används i **rolltilldelning och federated credential**. | |
| Ditt eget object ID | `az ad signed-in-user show --query id -o tsv` | |
| Cosmos endpoint | Cosmos-kontot → Overview → URI | |
| Middle URL / Downstream URL | Web appen → Overview → Default domain | |

**Ordning:** du bygger inifrån och ut, alltså Downstream, sedan Middle, sedan Client. Varje lager behöver ID:n från lagret under.

➡️ Nästa: [Lektion 1 – Koncept](01-koncept.md)
