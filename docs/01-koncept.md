# Lektion 1 – Koncept

**Mål:** förstå *varför* varje del finns innan du klickar i portalen.

---

## 1.1 OAuth 2.0 och OpenID Connect (OIDC)

| | OAuth 2.0 | OpenID Connect |
|---|---|---|
| Syfte | **Auktorisation**: ge en app åtkomst till ett API | **Autentisering**: vem är användaren? |
| Resultat | **Access token** (till API:et) | **ID token** (till klienten) |
| Mottagare | Resursservern (API:et) | Klientappen |

> Tumregel: **ID token läser klienten. Access token skickas till API:et och klienten ska behandla den som en ogenomskinlig sträng.**

I den här POC:n är det access tokens som spelar roll.

## 1.2 Public och confidential client

| Typ | Kan hålla en hemlighet? | Exempel | Här |
|---|---|---|---|
| **Public client** | Nej (koden körs hos användaren) | SPA, mobilapp, desktop- och konsolapp | `poc-client` |
| **Confidential client** | Ja (körs på en server) | Webbapp, web-API, daemon | `poc-middle-api` |

Eftersom en public client inte kan bevisa vem den är med en hemlighet behöver den **PKCE**.

## 1.3 Authorization Code Flow med PKCE

PKCE (uttalas "pixy", RFC 7636) skyddar mot att någon snappar upp *authorization code* (till exempel en annan app på samma dator som lyssnar på samma redirect URI).

```
Klient                               Entra ID
  │ 1. Skapa slumpmässig code_verifier  │
  │    code_challenge = BASE64URL(SHA256(code_verifier))
  │                                     │
  │ 2. /authorize?response_type=code    │
  │      &client_id=...&scope=...       │
  │      &code_challenge=...            │
  │      &code_challenge_method=S256 ──►│  Användaren loggar in (MFA, CA, consent)
  │                                     │
  │ 3. ◄── redirect http://localhost?code=XYZ
  │                                     │
  │ 4. POST /token                      │
  │      grant_type=authorization_code  │
  │      &code=XYZ                      │
  │      &code_verifier=... ───────────►│  Entra kontrollerar att
  │                                     │  SHA256(verifier) == challenge
  │ 5. ◄── access_token, id_token, refresh_token
```

- Den som bara har `code` kan inte lösa in den, eftersom `code_verifier` också krävs och den har aldrig lämnat klienten.
- **MSAL gör allt detta automatiskt** i `AcquireTokenInteractive`. Du skriver ingen PKCE-kod själv, men det är viktigt att förstå vad som händer.
- Implicit flow (token direkt i URL:en) är föråldrat. Använd alltid Auth Code + PKCE.

## 1.4 Access token och viktiga claims

En access token från Entra är en JWT: `header.payload.signatur`. Viktiga claims i payload:

| Claim | Betydelse | Exempel |
|---|---|---|
| `aud` | **Audience**, vilket API token är till för. API:et *måste* kontrollera den. | `<middle-client-id>` (v2) eller `api://<id>` (v1) |
| `iss` | Utfärdare (tenant) | `https://login.microsoftonline.com/<tid>/v2.0` |
| `tid` | Tenant ID | |
| `oid` | Användarens unika och stabila objekt-ID. Använd detta som användarnyckel. | |
| `azp` | **Authorized party**, vilken klient som begärde token (v2). I v1 heter det `appid`. | `poc-client` och efter OBO `poc-middle-api` |
| `scp` | **Delegerade scopes** som klienten fått för användarens räkning | `access_as_user` |
| `roles` | **App roles** som användaren (eller appen) har tilldelats *på API:et* | `["Middle.Reader"]` |
| `exp`, `nbf` | Giltighetstid (normalt 60–90 min) | |
| `ver` | Tokenversion | `2.0` |

## 1.5 Scopes och app roles: den viktigaste skillnaden

| | **Scope (delegerad permission)** | **App role** |
|---|---|---|
| Svarar på | *Vad får klientappen göra för användarens räkning?* | *Vad får den här användaren (eller appen) göra i API:et?* |
| Definieras | Expose an API på API:ets app reg | App roles på API:ets app reg |
| Beviljas genom | **Consent** (användare eller admin) till *klientappen* | **Tilldelning** av *användare/grupp* i Enterprise apps |
| Claim | `scp` (mellanslagsseparerad sträng) | `roles` (array) |
| Exempel | `access_as_user`, `Orders.Read` | `Middle.Reader`, `Admin` |

Ett API behöver båda kontrollerna:
1. **Scope:** "klienten har rätt att anropa mig för en användare". Det skyddar mot att en godtycklig app använder användarens identitet.
2. **Roll:** "användaren har rätt att göra just detta". Det är din affärsbehörighet.

Effektiv behörighet = **skärningen** av vad klienten fått (scope) och vad användaren får (roll).

> App roles kan också tilldelas *applikationer* (allowed member type "Applications"). De används vid **client credentials** (app-only), och då finns `roles` men inget `scp`. Det tas upp i lektion 10.

## 1.6 On-Behalf-Of (OBO)

**Problem:** Middle API har fått en token med `aud = middle`. Om Middle skickar *samma* token vidare till Downstream ska Downstream avvisa den, eftersom fel `aud` betyder att token inte är till för Downstream.

**Lösning:** Middle växlar in token hos Entra:

```
Middle API                                   Entra ID
   │ POST /oauth2/v2.0/token                     │
   │   grant_type=urn:ietf:params:oauth:grant-type:jwt-bearer
   │   client_id=<middle>                        │
   │   client_secret=<middle-secret>   ← Middle bevisar vem den är
   │   assertion=<användarens inkommande token>  │
   │   scope=api://<downstream>/access_as_user   │
   │   requested_token_use=on_behalf_of ────────►│ Kontrollerar:
   │                                             │  • assertion.aud == middle
   │                                             │  • middle har permission till downstream + consent
   │                                             │  • CA-policyer för downstream
   │ ◄── access_token (aud=downstream, azp=middle, samma oid/användare)
```

Viktigt att veta om OBO:
- Den nya token **representerar fortfarande användaren** (`oid`, `name`), men `azp` är nu Middle.
- `roles` i den nya token är användarens roller **på Downstream**, inte på Middle. Roller ärvs inte; varje API har sina egna roller och tilldelningar.
- `scp` i den nya token är de scopes som **Middle** har fått på Downstream.
- Middle måste vara en **confidential client** (secret, certifikat eller federated credential).
- **Consent:** användaren kan inte ge consent interaktivt mitt i ett OBO-anrop (det finns ingen webbläsare). Lös det med admin consent eller `knownClientApplications` (kombinerat samtycke, lektion 4).
- Microsoft.Identity.Web **cachar** OBO-token, så du gör inte ett Entra-anrop per request.

## 1.7 Consent

- **User consent:** användaren godkänner "poc-client vill komma åt poc-middle-api för din räkning".
- **Admin consent:** en admin godkänner för hela tenanten, och användarna får ingen fråga. Det krävs ofta, eftersom många organisationer har stängt av user consent.
- App roles kräver *inte* consent, de kräver *tilldelning*.

---

## Kontrollfrågor

1. Varför räcker det inte att en konsolapp har en client secret i stället för PKCE?
2. Vilket claim ska Downstream API kontrollera för att veta att token var avsedd för det?
3. En användare har rollen `Middle.Writer` men ingen roll på Downstream. Vad händer när Middle gör OBO och anropar `GET /api/data` på Downstream?
4. Vad är skillnaden mellan `scp` och `roles`, och vilken beviljas via consent?
5. Varför kan Middle inte bara skicka vidare klientens token till Downstream?
6. Vad står i `azp` i den token som Downstream tar emot?

<details>
<summary>Svar</summary>

1. En hemlighet i en app som distribueras till användare kan extraheras, så den är ingen riktig hemlighet. PKCE bevisar i stället att *samma instans* som startade inloggningen också löser in koden.
2. `aud` (Microsoft.Identity.Web validerar den mot `ClientId`/`Audience`), plus `iss` och signaturen.
3. OBO-token har inga `roles` för Downstream, så Downstream svarar **403 Forbidden**. Middle returnerar då `downstreamStatus: 403`.
4. `scp` är vad klientappen får göra för användaren och beviljas via consent. `roles` är vad användaren får göra och beviljas via tilldelning.
5. Token har `aud = middle`. Downstream skulle (korrekt) avvisa den med 401. Att ta emot tokens med fel audience är en säkerhetsrisk.
6. Middle API:s client ID (`poc-middle-api`).
</details>

➡️ Nästa: [Lektion 2 – App registration för Downstream API](02-appreg-downstream.md)
