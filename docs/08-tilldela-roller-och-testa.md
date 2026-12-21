# Lektion 8 – Tilldela roller och testa hela kedjan

**Mål:** se med egna ögon hur scopes, roller och OBO samverkar.

## 8.1 Tilldela app roles

App roles tilldelas på **Enterprise application** (service principal), *inte* på App registration.

1. Entra admin center → **Identity → Applications → Enterprise applications**
2. Ta bort filtret *Application type == Enterprise Applications* om dina appar inte syns, och sök på `poc-middle-api`.
3. **Users and groups → + Add user/group**
4. Users: välj dig själv. Select a role: `Middle Reader`. **Assign**.
5. Upprepa för `poc-downstream-api`: dig själv → `Downstream Reader`.

> Tilldelning till **grupper** kräver Entra ID P1/P2. Nästlade grupper stöds inte för app roles.

**Viktigt:** roller hamnar i token *när den utfärdas*. Hämta en ny token efter en ändring: i klienten väljer du **9** (logga ut) och sedan **1** (logga in).

## 8.2 Testmatris

Kör båda API:erna och klienten. Fyll i tabellen och jämför med förväntat resultat:

| # | Roller på Middle | Roller på Downstream | 4 `/reader` | 5 `/writer` | 6 `/downstream` | 7 `/downstream-write` |
|---|---|---|---|---|---|---|
| A | – | – | 403 | 403 | 403 | 403 |
| B | Reader | – | 200 | 403 | 200 *(downstreamStatus **403**)* | 403 |
| C | Reader | Reader | 200 | 403 | 200 *(downstreamStatus 200)* | 403 |
| D | Writer | Reader | 200 | 200 | 200 *(200)* | 200 *(downstreamStatus **403**)* |
| E | Writer | Writer | 200 | 200 | 200 *(200)* | 200 *(200)* |

**Fall B är nyckeln till förståelsen:** Middle släpper in dig, OBO *lyckas* (Middle får en token), men Downstream nekar eftersom OBO-token saknar `Downstream.*`-roller. Roller ärvs inte genom OBO.

Testa också:
- **8** (utan token): 401 med `WWW-Authenticate: Bearer`.
- Logga in med testanvändaren som inte har några roller och bekräfta fall A.

## 8.3 Granska tokens före och efter OBO

1. Välj **2** i klienten. Det är token *till Middle*. Kopiera den gärna till [jwt.ms](https://jwt.ms).
2. Välj **6** och titta på `downstreamBody.tokenInfo`. Det är claims från token *till Downstream* (OBO).

| Claim | Token till Middle | OBO-token till Downstream |
|---|---|---|
| `aud` | Middle client ID | **Downstream** client ID |
| `azp` | **poc-client** | **poc-middle-api** |
| `oid`, `name` | du | **samma** du |
| `scp` | `access_as_user` (Middle) | `access_as_user` (Downstream) |
| `roles` | `Middle.*` | `Downstream.*` |

## 8.4 Följ flödet i loggarna
Middle API loggar `Microsoft.Identity` på Information-nivå. Vid första anropet till `/api/downstream` syns ett token-anrop. Vid nästa anrop används cachen. Sätt `"Microsoft.Identity": "Debug"` i `appsettings.json` om du vill se mer.

## Kontrollfrågor
1. Du ger dig själv `Middle.Writer` men får fortfarande 403 på `/api/writer`. Vad är troligast fel?
2. Varför får du `200` från Middle men `downstreamStatus: 403` i fall B?
3. Vilken komponent ska ansvara för att kontrollera `Downstream.Writer`?

<details><summary>Svar</summary>

1. Du använder en gammal token. Logga ut (9) och in (1) igen. Kontrollera också att Value är exakt `Middle.Writer`.
2. Middle-anropet är godkänt (du har `Middle.Reader`). Middle returnerar 200 och rapporterar Downstreams svar. Downstream nekade eftersom OBO-token saknar Downstream-roll.
3. Downstream själv. Varje API ansvarar för sin egen auktorisering och ska aldrig lita på att anroparen redan har kontrollerat.
</details>

➡️ Nästa: [Lektion 9 – Felsökning](09-felsokning.md)
