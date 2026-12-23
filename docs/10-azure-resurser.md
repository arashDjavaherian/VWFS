# Lektion 10 – Azure-resurser: managed identity, Cosmos DB och App Service

**Mål:** skapa de Azure-resurser som Middle API behöver för att läsa och skriva i Cosmos DB **utan nycklar eller connection strings**, och förstå varför varje del behövs.

Du kan göra lektionen på två sätt. Välj **ett** av dem:
- **Del A – Portalen steg för steg** (rekommenderas första gången). Du ser varje resurs och varje koppling.
- **Del B – Bicep** (samma sak som kod). Bra när du vill göra om allt, granska det eller köra det i en pipeline.

Båda vägarna slutar i samma [kontrollpunkt](#kontrollpunkt). Lektion 11 bygger koden och driftsätter den.

Referens: [`infra/`](../infra)

## 10.0 Koncept (läs först)

### Managed identity
En **managed identity** är en identitet i Entra ID som Azure sköter åt dig. Appen får tokens från en lokal endpoint i App Service, och det finns ingen hemlighet som du kan läcka, rotera eller glömma.

| Typ | Livscykel | När |
|---|---|---|
| System-assigned | Skapas och raderas *med* resursen (till exempel web appen). En per resurs. | Enkla fall med en app och en identitet |
| **User-assigned** | Egen Azure-resurs. Kopplas till en eller flera resurser. | När du vill ge behörigheter *innan* appen finns, dela identitet eller behålla den när appen byggs om. **Det använder vi.** |

### Två ID:n, två användningsområden
En user-assigned identity har två GUID:er som ofta blandas ihop:

| ID | Kallas också | Används till |
|---|---|---|
| **Client ID** | Application ID | I **koden/konfigurationen**, för att välja *vilken* identitet appen ska använda (`ManagedIdentityClientId`) |
| **Principal ID** | Object ID | I **rolltilldelningar** och i **federated credential** på en app registration |

### Control plane och data plane
| | Control plane | Data plane |
|---|---|---|
| Vad | Hantera resurser: skapa konto, databas, container, ändra inställningar | Arbeta med data: läsa och skriva dokument |
| API | Azure Resource Manager (`management.azure.com`) | Kontots egen endpoint (`<konto>.documents.azure.com`) |
| Behörighet | Azure RBAC, bladet **Access control (IAM)** | Cosmos DB:s **egna** data-roller (`sqlRoleAssignments`) |

> **Viktigt:** att ge någon *Contributor* eller *Cosmos DB Account Contributor* under **Access control (IAM)** ger **ingen** åtkomst till dokumenten. Data plane-roller för Cosmos DB for NoSQL kan **inte hanteras i portalen**. Du sätter dem med Azure CLI, PowerShell eller Bicep.

Vi använder den inbyggda rollen **Cosmos DB Built-in Data Contributor** (`00000000-0000-0000-0000-000000000002`). Den får läsa och skriva dokument, men **inte** skapa databaser eller containrar (det är control plane). Därför skapar vi databas och container här, i infrastrukturen, och inte i koden.

### Två lager av behörighet
| Lager | Vem | Kontrolleras av |
|---|---|---|
| Användare → Middle API | Den inloggade användaren | Middle API:s policys (`Middle.Reader`/`Middle.Writer`) från lektion 4–5 |
| Middle API → Cosmos DB | **Appen själv** (managed identity) | Cosmos DB:s data-roll |

Middle API som *tjänst* får alltid läsa och skriva i Cosmos. Vilken *användare* som får göra vad avgörs av Middle API innan Cosmos ens anropas. Jämför med OBO, där Middle agerar *som användaren* mot Downstream.

### Det här bygger du
```
                       rg-poc-mi (Sweden Central)
 ┌──────────────────────────────────────────────────────────────────────┐
 │                                                                      │
 │  pocmi-middle-<x> (App Service) ──── OBO ────► pocmi-downstream-<x>  │
 │        │        ▲                              (App Service)         │
 │        │        │ kopplad till appen                                 │
 │        │   pocmi-middle-id (user-assigned managed identity)          │
 │        │        ▲                                                    │
 │        │        │ data-roll: Built-in Data Contributor på /dbs/poc   │
 │        ▼        │                                                    │
 │  Cosmos DB (serverless, nycklar avstängda)                           │
 │  databas poc / container notes, partitionsnyckel /userId             │
 │                                                                      │
 └──────────────────────────────────────────────────────────────────────┘
   Entra: poc-middle-api får en federated credential som pekar på
   pocmi-middle-id, så att OBO fungerar utan secret (lektion 11).
```

### Förutsättningar
- En **Azure-prenumeration** där du får skapa resurser. Rollen **Contributor** på resursgruppen räcker, även för Cosmos data-rollerna eftersom de inte är Azure RBAC (du behöver alltså inte *Owner* eller *User Access Administrator*).
- Portalen: [https://portal.azure.com](https://portal.azure.com), i samma katalog (tenant) som dina app registrations.
- **Kostnad:** App Service B1 kostar några kronor per dag så länge den finns. Cosmos DB serverless kostar nästan inget vid den här mängden data. Städa upp efteråt (lektion 12.7).

---

## Del A – Portalen steg för steg

> Fältnamn och placering kan skilja lite mellan portalversioner. Leta efter namnen i fetstil.

### A.1 Resursgrupp
1. Sök på **Resource groups** → **+ Create**
2. Resource group: `rg-poc-mi`, Region: **Sweden Central**
3. **Review + create** → **Create**

### A.2 User-assigned managed identity
1. Sök på **Managed Identities** → **+ Create**
2. Resource group: `rg-poc-mi`, Region: **Sweden Central**, Name: `pocmi-middle-id`
3. **Review + create** → **Create**
4. Öppna identiteten → **Overview**. Skriv upp **Client ID** och **Object (principal) ID** på anteckningsbladet. Läs [Två ID:n](#två-idn-två-användningsområden) igen om du är osäker på vilken som är vilken.

### A.3 Cosmos DB-konto
1. Sök på **Azure Cosmos DB** → **+ Create** → **Azure Cosmos DB for NoSQL** → **Create**
2. **Basics**
   | Fält | Värde |
   |---|---|
   | Workload type (om det visas) | valfritt, det påverkar bara förvalda inställningar |
   | Resource group | `rg-poc-mi` |
   | Account name | `pocmi-cosmos-<dina initialer>` (globalt unikt, små bokstäver) |
   | Location | **Sweden Central** |
   | Capacity mode | **Serverless** |
3. **Networking:** Connectivity method **All networks** (se [Identitet är inte nätverksisolering](#identitet-är-inte-nätverksisolering))
4. **Security:** **Key-based authentication** → **Disable**. Det här är den viktigaste inställningen i lektionen: kontots nycklar slutar fungera, och alla anrop måste ha en Entra-token *och* en data-roll.
5. **Review + create** → **Create**. Det tar några minuter.
6. Öppna kontot → **Overview**. Skriv upp **URI** (till exempel `https://pocmi-cosmos-js.documents.azure.com:443/`) som *Cosmos endpoint*.

### A.4 Databas och container (Cloud Shell)
Databas och container skapas via Resource Manager (control plane). Det fungerar oberoende av nycklar och data-roller. Vi gör det i **Cloud Shell** eftersom resten av Cosmos-stegen ändå måste göras där.

1. Klicka på Cloud Shell-ikonen (`>_`) i portalens topprad och välj **Bash**. Första gången får du välja prenumeration (ingen lagring behövs).
2. Kör, med ditt kontonamn:
   ```bash
   RG=rg-poc-mi
   ACCOUNT=pocmi-cosmos-<dina initialer>

   az cosmosdb sql database create -g $RG -a $ACCOUNT -n poc
   az cosmosdb sql container create -g $RG -a $ACCOUNT -d poc -n notes --partition-key-path /userId
   ```
3. Partitionsnyckeln `/userId` kommer att vara användarens `oid` från token. Varje användare får sin egen partition.

### A.5 Data-roller (Cloud Shell)
Börja med att titta på fel ställe, så att du känner igen det:
1. Öppna Cosmos-kontot → **Access control (IAM)** → **Roles**. Här finns roller som *Cosmos DB Account Reader* och *DocumentDB Account Contributor*. De styr control plane. Ingen av dem ger åtkomst till dokumenten, och portalen har inget gränssnitt för data-roller.

Tilldela rollerna i Cloud Shell i stället (samma session som i A.4):
```bash
MI_PRINCIPAL_ID=<Object (principal) ID från A.2>

# Middle API:s managed identity: läsa och skriva dokument i databasen "poc"
az cosmosdb sql role assignment create -g $RG -a $ACCOUNT \
  --role-definition-id 00000000-0000-0000-0000-000000000002 \
  --principal-id $MI_PRINCIPAL_ID \
  --scope "/dbs/poc"

# Ditt eget konto: Middle API kör som DU när du kör den lokalt (lektion 11.4)
DEV_ID=$(az ad signed-in-user show --query id -o tsv)
az cosmosdb sql role assignment create -g $RG -a $ACCOUNT \
  --role-definition-id 00000000-0000-0000-0000-000000000002 \
  --principal-id $DEV_ID \
  --scope "/dbs/poc"

# Kontrollera
az cosmosdb sql role assignment list -g $RG -a $ACCOUNT -o table
```
- `--principal-id` är **principal (object) ID**, inte client ID.
- `--scope "/dbs/poc"` ger åtkomst till en databas. `/` skulle ge hela kontot, och `/dbs/poc/colls/notes` bara en container. Vi väljer databasen: minsta behörighet som räcker.
- Din egen tilldelning finns bara för lokal utveckling. Ditt konto *står i för* tjänsten när den körs på din dator. I produktion ska bara den managed identityn ha rollen.
- Skriv upp ditt eget object ID (`echo $DEV_ID`) på anteckningsbladet.

### A.6 App Service-plan och Downstream API
1. Sök på **App Services** → **+ Create** → **Web App**
2. **Basics**
   | Fält | Värde |
   |---|---|
   | Resource group | `rg-poc-mi` |
   | Name | `pocmi-downstream-<dina initialer>` (blir `<namn>.azurewebsites.net`, eller med ett unikt suffix) |
   | Publish | **Code** |
   | Runtime stack | **.NET 11** |
   | Operating System | **Linux** |
   | Region | **Sweden Central** |
   | Linux Plan | **Create new** → `pocmi-plan` |
   | Pricing plan | **Basic B1** |
3. **Deployment:** **Basic authentication** → **Disable** (om fliken visar det).
4. **Monitoring:** Application Insights **No** (för enkelhetens skull).
5. **Review + create** → **Create**
6. När appen finns: gå till **Settings → Configuration → General settings** och kontrollera:
   | Inställning | Värde |
   |---|---|
   | **HTTPS Only** | On |
   | **Minimum Inbound TLS Version** | 1.2 |
   | **FTP state** / FTP | Disabled |
   | **SCM Basic Auth Publishing Credentials** | Off |
   | **FTP Basic Auth Publishing Credentials** | Off |
7. **Save**. Skriv upp appens URL (**Overview → Default domain**) som *Downstream URL*.

> **Basic auth av** betyder att ingen kan driftsätta med användarnamn och lösenord. Även driftsättning kräver en Entra-identitet (`az login`) med behörighet på appen.
>
> **App Service Authentication (Easy Auth) ska vara av.** API:erna validerar själva sina tokens med Microsoft.Identity.Web (lektion 3 och 5). Easy Auth skulle lägga ett extra lager framför som vi inte behöver och som döljer det du ska lära dig.

### A.7 Middle API med managed identity
1. Skapa en till **Web App** precis som i A.6, men med Name `pocmi-middle-<dina initialer>` och samma plan `pocmi-plan`.
2. Samma hardening som i A.6 steg 6.
3. **Settings → Identity → User assigned → + Add** → välj `pocmi-middle-id` → **Add**.
   Nu kan appen hämta tokens för identiteten. Fliken *System assigned* lämnar du **Off**.
4. **Settings → Environment variables → App settings** → lägg till:
   | Name | Value |
   |---|---|
   | `Cosmos__Endpoint` | Cosmos endpoint från A.3 |
   | `Cosmos__ManagedIdentityClientId` | **Client ID** från A.2 |
   | `AzureAd__ClientCredentials__0__SourceType` | `SignedAssertionFromManagedIdentity` |
   | `AzureAd__ClientCredentials__0__ManagedIdentityClientId` | **Client ID** från A.2 |
   | `DownstreamApi__BaseUrl` | Downstream URL från A.6, med `https://` och avslutande `/` |
5. **Apply** → **Confirm**. Skriv upp *Middle URL*.

Om app settings:
- App settings blir miljövariabler och skriver över `appsettings.json`. `__` motsvarar `:` i .NET-konfiguration, så `Cosmos__Endpoint` blir `Cosmos:Endpoint`.
- **Inga hemligheter.** Cosmos har inga nycklar, och client secret för OBO ersätts av den managed identityn (de två `AzureAd__ClientCredentials__0__…`-raderna). Det kräver en federated credential på app registrationen, som du skapar i lektion 11.5.
- En user-assigned identity **måste anges med client ID**. Utan det letar SDK:t efter en system-assigned identity, som inte finns.

Gå vidare till [kontrollpunkten](#kontrollpunkt).

---

## Del B – Bicep

Samma resurser och kopplingar som i del A, som kod. Läs filerna uppifrån och ned. Kommentarerna förklarar varje säkerhetsval.

```
infra/
  main.bicep                  # orkestrering: parametrar, moduler, outputs
  main.bicepparam             # dina parametervärden
  modules/
    identity.bicep            # user-assigned managed identity
    cosmos.bicep              # konto (serverless, nycklar av), databas poc, container notes
    cosmos-data-roles.bicep   # data plane-roller: managed identity + valfritt ditt konto
    appservice.bicep          # B1-plan, två web apps, hardening, identitet och app settings på Middle
```

Rolltilldelningarna ligger i en egen modul. Då hittar du "vem får göra vad i Cosmos" på ett ställe, skilt från resursen som skyddas.

### B.1 Portalsteg ↔ Bicep

| Del A | Bicep | Nyckelrader |
|---|---|---|
| A.1 Resursgrupp | `az group create` (utanför Bicep) | |
| A.2 Managed identity | `identity.bicep` | `userAssignedIdentities`, outputs `clientId`/`principalId` |
| A.3 Cosmos-konto | `cosmos.bicep` | `EnableServerless`, `disableLocalAuth: true` |
| A.4 Databas och container | `cosmos.bicep` | `sqlDatabases`, `containers`, `partitionKey: /userId` |
| A.5 Data-roller | `cosmos-data-roles.bicep` | `sqlRoleAssignments`, `scope: …/dbs/poc` |
| A.6 Plan och Downstream | `appservice.bicep` | `httpsOnly`, `minTlsVersion`, `ftpsState`, `basicPublishingCredentialsPolicies` |
| A.7 Middle med identitet | `appservice.bicep` | `identity: UserAssigned`, `appSettings` |

### B.2 Driftsätt
Från Cloud Shell (ladda upp eller klona repot) eller en lokal terminal med [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli):

```powershell
az login --tenant <TENANT_ID>
az account set --subscription <SUBSCRIPTION_ID>

# Ditt object ID, så att du kan köra Middle API lokalt mot Cosmos (lektion 11.4)
az ad signed-in-user show --query id -o tsv
```
Klistra in ditt object ID i `infra/main.bicepparam` (`developerPrincipalId`). Kör sedan:

```powershell
az group create --name rg-poc-mi --location swedencentral
az deployment group create --resource-group rg-poc-mi --parameters infra/main.bicepparam
```

Hämta outputs till anteckningsbladet:
```powershell
az deployment group show --resource-group rg-poc-mi --name main --query properties.outputs
```

| Output | Används till |
|---|---|
| `managedIdentityClientId` | App settings (redan satta av Bicep) och lektion 11 |
| `managedIdentityPrincipalId` | Federated credential i lektion 11.5 |
| `cosmosEndpoint` | `Cosmos:Endpoint` när du kör lokalt (lektion 11.4) |
| `middleAppName`, `downstreamAppName` | Driftsättning i lektion 11.6 |
| `middleUrl`, `downstreamUrl` | Klienten i lektion 11.7 |

> Bicep är idempotent: kör samma kommando igen så blir resultatet detsamma. Rolltilldelningarnas namn räknas fram med `guid()`, så inga dubbletter skapas.
>
> Federated credential på app registrationen är ett **Entra-objekt**, inte en Azure-resurs, och skapas därför inte av Bicep här. Du gör det i portalen i lektion 11.5. (Det går med Microsoft Graph Bicep-tillägget, se lektion 12.5.)

---

## Kontrollpunkt
Oavsett om du valde A eller B ska följande stämma:
- Resursgruppen `rg-poc-mi` innehåller en managed identity, ett Cosmos DB-konto, en App Service-plan och två web apps.
- Cosmos-kontot har nycklarna avstängda och containern finns:
  ```bash
  az cosmosdb show -g rg-poc-mi -n <konto> --query disableLocalAuth          # true
  az cosmosdb sql container list -g rg-poc-mi -a <konto> -d poc --query [].name   # ["notes"]
  ```
- `az cosmosdb sql role assignment list -g rg-poc-mi -a <konto> -o table` visar en tilldelning för den managed identityns principal ID (och för ditt eget object ID) med scope som slutar på `/dbs/poc`.
- Middle-appen: **Identity → User assigned** visar `pocmi-middle-id`. **Environment variables** visar de fem app settings.
- Båda apparna: **HTTPS Only** på och basic auth av.
- Anteckningsbladet har client ID, principal ID, Cosmos endpoint och båda URL:erna.

## Identitet är inte nätverksisolering
Cosmos-kontot har en **publik endpoint**. Utan en Entra-token med rätt data-roll kommer ingen åt datan, men endpointen går att nå från hela internet. I produktion lägger man oftast till ett nätverkslager:

| Alternativ | Hur | Nackdel |
|---|---|---|
| IP-brandvägg | Cosmos → Networking → *Selected networks*, App Services utgående IP-adresser och din egen IP | Måste uppdateras när IP-adresser ändras |
| Private endpoint | Cosmos får en privat IP i ett VNet, App Service använder VNet integration | Fler resurser och högre kostnad |

Vi hoppar över det här så att lektionen handlar om identitet. Försvar på djupet betyder dock båda lagren.

## Kontrollfrågor
1. Du ger den managed identityn rollen *Contributor* på Cosmos-kontot under **Access control (IAM)**. Varför får Middle API ändå 403 när det läser dokument?
2. Vilket ID använder du i `az cosmosdb sql role assignment create`, och vilket i appens konfiguration?
3. Varför skapas databasen och containern i infrastrukturen och inte med `CreateContainerIfNotExistsAsync()` i koden?
4. Vad händer om någon hittar kontots primärnyckel?
5. Varför har ditt eget konto en data-roll, och varför ska det inte finnas i produktion?

<details><summary>Svar</summary>

1. IAM styr control plane (Azure RBAC). Dokument skyddas av Cosmos DB:s egna data plane-roller, som måste tilldelas med CLI, PowerShell eller Bicep.
2. Rolltilldelningen använder **principal (object) ID**. Konfigurationen (`ManagedIdentityClientId`) använder **client ID**.
3. Att skapa databaser och containrar är control plane. Data Contributor får bara läsa och skriva dokument, så anropet skulle ge 403. Dessutom hör sådana ändringar hemma i versionshanterad infrastruktur.
4. Inget. Med `disableLocalAuth` avvisas alla anrop som signeras med nyckeln. Bara Entra-tokens med en data-roll fungerar.
5. När Middle API körs lokalt finns ingen managed identity, så den använder din inloggning (Azure CLI eller Visual Studio). I produktion ska bara tjänstens identitet ha åtkomst. Personliga konton med dataåtkomst är en risk och svåra att granska.
</details>

➡️ Nästa: [Lektion 11 – Middle API mot Cosmos DB med managed identity](11-middle-api-cosmos.md)
