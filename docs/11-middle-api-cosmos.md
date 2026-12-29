# Lektion 11 – Middle API mot Cosmos DB med managed identity

**Mål:** låta Middle API läsa och skriva i Cosmos DB med sin egen identitet, ersätta client secret för OBO med samma managed identity, driftsätta båda API:erna i Azure och se de två behörighetslagren fallera var för sig.

Referenskod: [`src/Poc.MiddleApi`](../src/Poc.MiddleApi) och [`src/Poc.Client`](../src/Poc.Client). Förutsätter [lektion 10](10-azure-resurser.md).

## Steg

### 11.1 Paket
```powershell
dotnet add src\Poc.MiddleApi package Microsoft.Azure.Cosmos
dotnet add src\Poc.MiddleApi package Azure.Identity
dotnet add src\Poc.MiddleApi package Newtonsoft.Json
```
- `Microsoft.Azure.Cosmos`: Cosmos DB SDK.
- `Azure.Identity`: credentials som hämtar Entra-tokens (`ManagedIdentityCredential`, `AzureCliCredential` med flera).
- `Newtonsoft.Json`: Cosmos SDK kräver en direkt referens, även om vi serialiserar med System.Text.Json.

### 11.2 Konfiguration: `appsettings.json`
```json
"Cosmos": {
  "Endpoint": "",
  "DatabaseName": "poc",
  "ContainerName": "notes",
  "ManagedIdentityClientId": ""
}
```
Lokalt fyller du bara i `Endpoint` (Cosmos endpoint från anteckningsbladet). `ManagedIdentityClientId` lämnas tomt lokalt. I Azure sätts båda som app settings (lektion 10, A.7), så du behöver inte ändra filen för Azure.

Ingen nyckel och ingen connection string, eftersom det inte finns någon att använda.

### 11.3 Koden: välj credential
Det viktigaste beslutet i koden är **vilken identitet** som pratar med Cosmos. Referenskoden väljer explicit, så att det alltid syns:

```csharp
var managedIdentityClientId = config["Cosmos:ManagedIdentityClientId"];
if (!string.IsNullOrWhiteSpace(managedIdentityClientId))
{
    // I Azure: den user-assigned managed identityn som är kopplad till App Service.
    return new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(managedIdentityClientId));
}

// Lokalt finns ingen managed identity, så din egen inloggning står i för den.
return new ChainedTokenCredential(
    new AzureCliCredential(new AzureCliCredentialOptions { TenantId = tenantId }),
    new VisualStudioCredential(new VisualStudioCredentialOptions { TenantId = tenantId }));
```

| Var | Credential | Identitet mot Cosmos |
|---|---|---|
| Azure | `ManagedIdentityCredential(client ID)` | `pocmi-middle-id` |
| Lokalt | `AzureCliCredential`, sedan `VisualStudioCredential` | Du (därför fick ditt konto en data-roll i lektion 10) |

> **Varför inte `DefaultAzureCredential`?** Den provar ett tiotal credentials i tur och ordning. Det är bekvämt, men vid fel ser du en lång lista misslyckade försök i stället för orsaken, och det syns inte i koden vilken identitet som används. För att lära sig (och ofta i produktion) är ett explicit val tydligare.

Sedan skapas klienten med en credential i stället för en nyckel:
```csharp
var client = new CosmosClient(endpoint, credential, new CosmosClientOptions
{
    UseSystemTextJsonSerializerWithOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
});
```
`CosmosClient` registreras som singleton. Den hämtar och förnyar tokens själv och ska återanvändas under appens hela livstid.

### 11.4 Koden: endpoints och två lager
| Endpoint | Policy (användaren) | Gör (appen) |
|---|---|---|
| `GET /api/notes` | Reader (`Middle.Reader` eller `Middle.Writer`) | Läser **dina** anteckningar från din partition |
| `POST /api/notes` | Writer (`Middle.Writer`) | Skapar en anteckning `{ "text": "..." }` |

```csharp
app.MapGet("/api/notes", (ClaimsPrincipal user, NotesStore notes) =>
        CallCosmos(notes, async () => Results.Ok(await notes.ListAsync(user.GetObjectId()!))))
    .RequireAuthorization("Reader");
```

- **Lager 1, användaren:** policyn körs först. Utan rätt roll får du 403 från Middle, och Cosmos anropas aldrig.
- **Lager 2, appen:** Middle API pratar med Cosmos som sig själv. Den managed identityn får alltid läsa och skriva, oavsett vem som anropar.
- **Objektnivå:** `userId` i dokumentet är alltid `oid` från token, aldrig ett värde från request body. `GET` läser bara partitionen `userId = oid`. Rollen avgör *om* du får läsa, `oid` avgör *vad* du ser (jämför lektion 12.4).

Ett dokument i containern:
```json
{ "id": "8c1f…", "userId": "<ditt oid>", "text": "Hej från Cosmos", "createdUtc": "2026-12-23T10:15:00+00:00" }
```

Felhantering i `CallCosmos`, så att du kan se *vilket lager* som sa nej:

| Svar från Middle | Betyder |
|---|---|
| **403** (tom body) | *Du* saknar roll i Middle API (lager 1) |
| **502** `Cosmos DB nekade appens identitet` | *Appen* saknar data-roll i Cosmos (lager 2). `detail` innehåller Cosmos meddelande, med principal ID och vilken action som nekades. |
| **502** `Kunde inte hämta token för Cosmos DB` | Appen fick ingen token alls: ingen identitet kopplad i Azure, eller inte inloggad lokalt |
| **503** `Cosmos DB är inte konfigurerat` | `Cosmos:Endpoint` saknas |

### 11.5 Kör lokalt
1. Logga in i Azure CLI i rätt tenant (eller logga in i Visual Studio med samma konto):
   ```powershell
   az login --tenant <TENANT_ID>
   ```
2. Sätt `Cosmos:Endpoint` i `src\Poc.MiddleApi\appsettings.json`.
3. Kör som tidigare:
   ```powershell
   dotnet run --project src\Poc.DownstreamApi   # terminal 1
   dotnet run --project src\Poc.MiddleApi       # terminal 2
   dotnet run --project src\Poc.Client          # terminal 3
   ```
4. I klienten: **1** (logga in), **11** (skriv en text), **10** (lista).

Middle API:s logg visar vid första anropet:
```
Cosmos: no managed identity configured, using developer login (Azure CLI, Visual Studio)
```

### 11.6 Federated credential: managed identity i stället för client secret
I Azure ska Middle API inte heller ha någon client secret för OBO. I stället litar app registrationen `poc-middle-api` på den managed identityn: appen hämtar en token för identiteten och använder den som *client assertion* mot Entra.

1. Entra admin center → **App registrations** → `poc-middle-api`
2. **Certificates & secrets → Federated credentials → + Add credential**
3. Federated credential scenario: **Managed identity**
4. **Select managed identity** → prenumerationen → *User-assigned managed identity* → `pocmi-middle-id`
5. Name: `pocmi-middle-id`
6. **Add**

Det portalen fyller i:
| Fält | Värde | Betyder |
|---|---|---|
| Issuer | `https://login.microsoftonline.com/<TENANT_ID>/v2.0` | Entra utfärdar den managed identityns token |
| Subject | Den managed identityns **principal (object) ID** | Bara *den* identiteten godtas |
| Audience | `api://AzureADTokenExchange` | Token är avsedd för tokenutbyte |

App settings från lektion 10 (`AzureAd__ClientCredentials__0__SourceType = SignedAssertionFromManagedIdentity` och `…__ManagedIdentityClientId`) gör att Microsoft.Identity.Web använder identiteten i stället för secret. Din client secret i user-secrets följer aldrig med till Azure, och används fortfarande lokalt.

> Det här kräver att du **äger** app registrationen. Admin consent behövs inte.

### 11.7 Driftsätt till App Service
```powershell
$RG = "rg-poc-mi"
$MIDDLE = "<middleAppName>"
$DOWNSTREAM = "<downstreamAppName>"

dotnet publish src\Poc.DownstreamApi -c Release -o publish\downstream
Compress-Archive -Path publish\downstream\* -DestinationPath publish\downstream.zip -Force
az webapp deploy --resource-group $RG --name $DOWNSTREAM --src-path publish\downstream.zip --type zip

dotnet publish src\Poc.MiddleApi -c Release -o publish\middle
Compress-Archive -Path publish\middle\* -DestinationPath publish\middle.zip -Force
az webapp deploy --resource-group $RG --name $MIDDLE --src-path publish\middle.zip --type zip
```
- `publish/` är git-ignorerad.
- Basic auth är avstängd, så `az webapp deploy` autentiserar med din Entra-inloggning (`az login`).
- Utan CLI: öppna `https://<app>.scm.azurewebsites.net/ZipDeployUI` (Kudu, inloggning med Entra) och dra zip-filen dit.

Kontrollera att apparna svarar:
```powershell
curl.exe -i https://<middle>.azurewebsites.net/api/whoami   # förvänta 401
```

### 11.8 Testa i Azure
Peka klienten mot Azure med en git-ignorerad `src\Poc.Client\appsettings.local.json`:
```json
{ "MiddleApi": { "BaseUrl": "https://<middle>.azurewebsites.net/" } }
```
Kör klienten (`dotnet run --project src\Poc.Client`) och testa:

| Val | Förväntat | Visar |
|---|---|---|
| **3** `/api/whoami` | 200 | Tokenvalidering fungerar i Azure |
| **6** `/api/downstream` | 200, `downstreamStatus` 200 | OBO med managed identity som federated credential, **utan secret** |
| **11** `POST /api/notes` | 201 | Skrivning till Cosmos med managed identity |
| **10** `GET /api/notes` | 200, din anteckning | Läsning, bara din partition |

Ta bort `appsettings.local.json` när du vill köra lokalt igen.

Vill du se loggarna: **Middle-appen → Monitoring → Log stream**. Där syns `Cosmos: using user-assigned managed identity <client ID>`.

### 11.9 Övningar: se lagren fallera
**A. Användaren saknar roll (lager 1).**
Ta bort din `Middle.Writer` (behåll `Middle.Reader`), logga ut (9) och in (1). Val **11** ger **403** från Middle. Cosmos anropades aldrig, och val **10** fungerar fortfarande.

**B. Appen saknar data-roll (lager 2), lokalt.**
Ta bort din egen data-roll i Cloud Shell:
```bash
az cosmosdb sql role assignment list -g rg-poc-mi -a <konto> -o table   # hitta Name för din tilldelning
az cosmosdb sql role assignment delete -g rg-poc-mi -a <konto> --role-assignment-id <Name> --yes
```
Kör Middle lokalt och välj **10**. Du får **502** `Cosmos DB nekade appens identitet` trots att du har rätt roll i Middle. `detail` visar ditt object ID och den nekade action. Återställ med kommandot i lektion 10, A.5 (eller kör Bicep igen).

**C. Reader räcker inte för att skriva.**
Ta bort din Contributor-tilldelning (som i B), tilldela dig själv *Data Reader* (`--role-definition-id 00000000-0000-0000-0000-000000000001`) och kör Middle lokalt. **10** fungerar, men **11** ger 502 med action `…/items/create`. Återställ till Contributor efteråt.

**D. Control plane i koden.**
Lägg tillfälligt till `client.CreateDatabaseIfNotExistsAsync("poc").GetAwaiter().GetResult();` efter att `client` skapats i `NotesStore.Create`. Middle-loggen visar en `CosmosException` med **403** trots Data Contributor (anropet ger 500, eftersom felet sker när `NotesStore` skapas). Att skapa databaser är control plane (lektion 10.0). Ta bort raden efteråt.

## Kontroll
- Lokalt: **10** och **11** fungerar, och loggen säger *developer login*.
- I Azure: **3**, **6**, **10** och **11** fungerar, och loggen säger *user-assigned managed identity*.
- Middle-appen har ingen client secret och Cosmos-kontot inga aktiva nycklar. Det finns ingen hemlighet i Azure.

## Kontrollfrågor
1. Middle API anropar både Downstream och Cosmos. Vilken identitet används mot respektive resurs?
2. Varför får Cosmos-dokumentets `userId` inte komma från request body?
3. Vad händer i Azure om du tar bort `Cosmos__ManagedIdentityClientId` men låter identiteten vara kopplad?
4. Vad händer om du tar bort den federated credential på `poc-middle-api`? Vilka menyval slutar fungera?

<details><summary>Svar</summary>

1. Mot Downstream: **användaren** via OBO (token med användarens `oid` men `azp = poc-middle-api`). Mot Cosmos: **appen själv** via managed identity, utan någon användare i token.
2. Då kan vem som helst med `Middle.Writer` skriva in andras `oid` och skapa data i deras partition. Identiteten ska alltid komma från den validerade token.
3. Koden tror att den körs lokalt och provar Azure CLI och Visual Studio, som inte finns i App Service. Du får 502 `Kunde inte hämta token för Cosmos DB`, och `detail` nämner AzureCliCredential och VisualStudioCredential. En user-assigned identity måste anges med client ID.
4. OBO misslyckas (val 6 och 7) med ett AADSTS-fel om att ingen matchande federated identity hittades. Cosmos (10 och 11) fungerar fortfarande, eftersom det inte går via app registrationen.
</details>

➡️ Nästa: [Lektion 12 – Produktion, fördjupning och städning](12-produktion-och-fordjupning.md)
