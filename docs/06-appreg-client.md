# Lektion 6 – App registration: `poc-client`

**Mål:** en public client som får logga in användare med Auth Code + PKCE och begära Middle API:s scope.

## Steg

### 6.1 Skapa registreringen
1. **+ New registration**
2. Name: `poc-client`, Single tenant
3. Redirect URI: välj plattform **Public client/native (mobile & desktop)** och ange `http://localhost`
4. **Register** och skriv upp **Client app client ID**

> Om du missade redirect URI: **Authentication → + Add a platform → Mobile and desktop applications** och sedan custom redirect `http://localhost`.

**Varför `http://localhost`?** MSAL.NET öppnar systemwebbläsaren och startar en tillfällig lyssnare på `http://localhost:<slumpmässig port>`. Entra tillåter valfri port för loopback-adresser (RFC 8252), så du registrerar `http://localhost` utan port.

### 6.2 Authentication-inställningar
- **Allow public client flows: No.** Inställningen gäller *bara* device code, ROPC och Windows Integrated Auth. Auth Code + PKCE fungerar utan den.
- Ingen client secret. En public client ska aldrig ha en hemlighet.

### 6.3 API permission till Middle API
1. **API permissions → + Add a permission → My APIs → `poc-middle-api`**
2. Delegated → `access_as_user` → **Add permissions**
3. **Grant admin consent for <tenant>**. Det är valfritt men gör att användarna slipper consent-dialogen.

> Utan admin consent får användaren vid första inloggningen frågan "poc-client vill … Acceptera?". Har du satt `knownClientApplications` på middle-API:et (lektion 4.4) ingår även Downstream-behörigheten i samma dialog.

### 6.4 Gå tillbaka till lektion 4.4
Lägg in klientens client ID i `knownClientApplications` på `poc-middle-api`.

## Kontroll
- Authentication: plattformen *Mobile and desktop applications* med `http://localhost`.
- API permissions: `poc-middle-api / access_as_user`.
- Inga certificates eller secrets.

## Kontrollfrågor
1. Varför behöver klienten ingen permission till Downstream API?
2. Vad betyder "Allow public client flows" och varför behövs den inte här?

<details><summary>Svar</summary>

1. Klienten pratar bara med Middle. Det är Middle som anropar Downstream med sin egen permission (OBO). Klienten känner inte ens till Downstream.
2. Den slår på flöden där public clients kan få tokens utan redirect (device code, ROPC och IWA). Auth Code + PKCE använder redirect och behöver den inte.
</details>

➡️ Nästa: [Lektion 7 – Bygg konsolklienten](07-console-client.md)
