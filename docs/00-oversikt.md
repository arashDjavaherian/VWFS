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
└──────┬────────┘
       │ 4. Bearer token (OBO)
       ▼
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

## Förkunskaper och verktyg

- **Entra-behörighet:** du ska kunna skapa app registrations och ge *admin consent*. Det kräver rollen Application Administrator, Cloud Application Administrator eller Global Administrator. Att tilldela användare app roles kräver att du äger enterprise-appen eller har någon av rollerna ovan.
- **Testanvändare:** gärna en extra användare utöver dig själv, så att du kan testa fallet "utan roll".
- **.NET SDK** (repot använder `net11.0`): `dotnet --list-sdks`
- **Webbläsare:** du använder [https://entra.microsoft.com](https://entra.microsoft.com) och [https://jwt.ms](https://jwt.ms) för att granska tokens.
- **Editor:** VS Code eller Visual Studio.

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

**Ordning:** du bygger inifrån och ut, alltså Downstream, sedan Middle, sedan Client. Varje lager behöver ID:n från lagret under.

➡️ Nästa: [Lektion 1 – Koncept](01-koncept.md)
