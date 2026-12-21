# Lektion 2 – App registration: `poc-downstream-api`

**Mål:** skapa en app registration som representerar ett API, exponera ett scope och definiera app roles.

> Portal: [https://entra.microsoft.com](https://entra.microsoft.com) → **Identity → Applications → App registrations**. Azure Portal → *Microsoft Entra ID → App registrations* fungerar också.

## Steg

### 2.1 Skapa registreringen
1. **+ New registration**
2. Name: `poc-downstream-api`
3. Supported account types: **Accounts in this organizational directory only (Single tenant)**
4. Redirect URI: *lämna tomt*. Ett API loggar aldrig in användare.
5. **Register**
6. Från **Overview**: skriv upp **Application (client) ID** och **Directory (tenant) ID** på anteckningsbladet.

### 2.2 Begär v2-tokens
Om du inte gör det här får API:et v1-tokens (`aud = api://...`, `appid` i stället för `azp`). Det fungerar, men gör det enklare att lära sig om alla tokens är v2.

1. **Manifest**
2. Leta upp `"requestedAccessTokenVersion"` (under `"api"`) och sätt den till `2`.
   *Visar portalen det äldre formatet (AAD Graph) heter fältet `"accessTokenAcceptedVersion"`.*
3. **Save**

> Tokenversionen bestäms av **API:ets** manifest, inte av vilken endpoint klienten använder.

### 2.3 Expose an API (scope)
1. **Expose an API**
2. Application ID URI → **Add** → acceptera förslaget `api://<downstream-client-id>` → **Save**
3. **+ Add a scope**
   | Fält | Värde |
   |---|---|
   | Scope name | `access_as_user` |
   | Who can consent? | **Admins and users** |
   | Admin consent display name | `Access poc-downstream-api as the signed-in user` |
   | Admin consent description | `Allows the app to call poc-downstream-api on behalf of the signed-in user.` |
   | User consent display name / description | (samma) |
   | State | Enabled |
4. **Add scope**. Hela scope-namnet blir `api://<downstream-client-id>/access_as_user`.

### 2.4 App roles
1. **App roles → + Create app role**
   | Fält | Roll 1 | Roll 2 |
   |---|---|---|
   | Display name | `Downstream Reader` | `Downstream Writer` |
   | Allowed member types | **Users/Groups** | **Users/Groups** |
   | Value | `Downstream.Reader` | `Downstream.Writer` |
   | Description | `Can read data` | `Can read and write data` |
   | Enabled | ✅ | ✅ |
2. **Value** är exakt det som hamnar i `roles`-claimet och det som koden kontrollerar. Det är skiftlägeskänsligt.

> *Users/Groups* = delegerade scenarier (användare). *Applications* = app-only (client credentials). *Both* = båda.

### 2.5 (Valfritt) Kräv tilldelning
**Enterprise applications** → `poc-downstream-api` → **Properties** → **Assignment required? = Yes**.
Då får användare utan tilldelning ingen token alls (AADSTS50105), i stället för en token utan roller. I den här POC:n låter vi det vara **No** så att du ser 403-fallet i API:et.

## Kontroll
- Overview visar Application ID URI `api://<id>`.
- Expose an API visar scopet `access_as_user` (Enabled).
- App roles visar två roller.
- Manifest har `requestedAccessTokenVersion: 2`.

## Kontrollfrågor
1. Varför har API:et ingen redirect URI?
2. Vad händer i koden om du skriver `downstream.reader` som Value men koden kräver `Downstream.Reader`?

<details><summary>Svar</summary>

1. Redirect URI används bara när en app tar emot ett svar från inloggningen. API:et tar bara emot bearer tokens.
2. `RequireRole` jämför exakt, så användaren får 403 trots att rollen är tilldelad.
</details>

➡️ Nästa: [Lektion 3 – Bygg Downstream API](03-downstream-api.md)
