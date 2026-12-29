# Lektion 4 – App registration: `poc-middle-api`

**Mål:** en app registration som är *både* ett API (tar emot tokens) *och* en confidential client (hämtar tokens via OBO).

## Steg

### 4.1 Skapa och exponera API:et
Upprepa lektion 2, steg 2.1–2.4, med följande värden:

| | Värde |
|---|---|
| Name | `poc-middle-api` |
| Manifest | `requestedAccessTokenVersion: 2` |
| Application ID URI | `api://<middle-client-id>` |
| Scope | `access_as_user` (Admins and users) |
| App roles | `Middle.Reader` och `Middle.Writer` (Users/Groups) |

Skriv upp **Middle API client ID** på anteckningsbladet.

### 4.2 Client secret (credential för OBO)
1. **Certificates & secrets → Client secrets → + New client secret**
2. Description: `poc-obo`, Expires: 90 dagar (kort, det är en POC)
3. **Kopiera Value direkt.** Det visas bara en gång. (*Secret ID* är inte hemligheten.)
4. Spara det **inte** i en fil i repot. I lektion 5 lägger du det i `dotnet user-secrets`.

> I produktion föredras **certifikat** eller **managed identity / federated identity credential** framför secrets. Managed identity som federated credential bygger du i lektion 11, se även lektion 12.

### 4.3 API permission till Downstream (det som gör OBO möjligt)
1. **API permissions → + Add a permission → My APIs** (eller *APIs my organization uses*) → `poc-downstream-api`
2. **Delegated permissions** → bocka i `access_as_user` → **Add permissions**
3. Klicka **Grant admin consent for <tenant>** → Yes. Status ska bli grön: *Granted for …*

> Den förvalda `Microsoft Graph / User.Read` kan ligga kvar, den skadar inte.

**Varför admin consent här?** OBO sker server-till-server, så det finns ingen webbläsare där användaren kan godkänna. Utan consent misslyckas OBO med `AADSTS65001`.

### 4.4 (Rekommenderat) `knownClientApplications`
Det här gör att när en användare ger consent till klienten ger hen samtidigt consent till middle API:ets nedströms-behörigheter (*kombinerat samtycke*). Det är mest användbart när du *inte* vill ge admin consent.

Du behöver `poc-client`'s client ID, så **kom tillbaka hit efter lektion 6**:
1. `poc-middle-api` → **Manifest**
2. `"knownClientApplications": ["<CLIENT_APP_CLIENT_ID>"]` (finns under `"api"` i det nya formatet)
3. Save

## Kontroll
- API permissions: `poc-downstream-api / access_as_user` (Delegated, *Granted*).
- Certificates & secrets: en aktiv secret.
- Expose an API och App roles är konfigurerade.

## Kontrollfrågor
1. Varför behöver Middle en credential men inte Downstream?
2. Vilket fel får du om du glömmer admin consent i 4.3?

<details><summary>Svar</summary>

1. Middle *hämtar* tokens från Entra (OBO) och måste bevisa sin identitet. Downstream validerar bara tokens.
2. `AADSTS65001: The user or administrator has not consented to use the application…`. Middle API returnerar det som 403 med en problem-detail.
</details>

➡️ Nästa: [Lektion 5 – Bygg Middle API med OBO](05-middle-api.md)
