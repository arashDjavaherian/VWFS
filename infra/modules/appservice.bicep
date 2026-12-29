// App Service: one Linux plan with two web apps (Middle API and Downstream API).
//
// Only Middle API gets the managed identity: it is the only app that calls other Azure
// resources (Cosmos DB) and Entra (OBO). Downstream API only validates incoming tokens.

@description('Azure region.')
param location string

@description('App Service plan name.')
param planName string

@description('Web app name for Middle API (globally unique, becomes <name>.azurewebsites.net).')
param middleAppName string

@description('Web app name for Downstream API (globally unique).')
param downstreamAppName string

@description('Resource ID of the user-assigned managed identity.')
param identityId string

@description('Client ID of the user-assigned managed identity.')
param identityClientId string

@description('Cosmos DB endpoint.')
param cosmosEndpoint string

// .NET 11 on Linux.
var linuxFxVersion = 'DOTNETCORE|11.0'

// Hardening shared by both apps.
var siteConfigBase = {
  linuxFxVersion: linuxFxVersion
  minTlsVersion: '1.2'
  scmMinTlsVersion: '1.2'
  ftpsState: 'Disabled'
  http20Enabled: true
}

resource plan 'Microsoft.Web/serverfarms@2024-04-01' = {
  name: planName
  location: location
  kind: 'linux'
  sku: {
    name: 'B1'
    tier: 'Basic'
  }
  properties: {
    reserved: true // required for Linux plans
  }
}

resource downstream 'Microsoft.Web/sites@2024-04-01' = {
  name: downstreamAppName
  location: location
  kind: 'app,linux'
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: siteConfigBase
  }
}

resource middle 'Microsoft.Web/sites@2024-04-01' = {
  name: middleAppName
  location: location
  kind: 'app,linux'
  // Attach the user-assigned identity. The app can now get tokens for it from the local
  // identity endpoint (IDENTITY_ENDPOINT) without any secret.
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${identityId}': {}
    }
  }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: union(siteConfigBase, {
      // App settings become environment variables and override appsettings.json.
      // "__" in the name means ":" in .NET configuration. No secrets in here.
      appSettings: [
        // Cosmos: which account, and WHICH identity to use (a user-assigned identity must be named).
        {
          name: 'Cosmos__Endpoint'
          value: cosmosEndpoint
        }
        {
          name: 'Cosmos__ManagedIdentityClientId'
          value: identityClientId
        }
        // OBO: replace the client secret with the managed identity as a federated credential.
        // Requires the federated credential on the poc-middle-api app registration (docs/11).
        {
          name: 'AzureAd__ClientCredentials__0__SourceType'
          value: 'SignedAssertionFromManagedIdentity'
        }
        {
          name: 'AzureAd__ClientCredentials__0__ManagedIdentityClientId'
          value: identityClientId
        }
        // localhost does not exist in App Service: call the Downstream web app instead.
        {
          name: 'DownstreamApi__BaseUrl'
          value: 'https://${downstream.properties.defaultHostName}/'
        }
      ]
    })
  }
}

// Turn off basic authentication (username/password) for FTP and SCM (Kudu) on both apps.
// Deployment then also requires an Entra identity (az login) with access to the app.
resource middleFtp 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-04-01' = {
  parent: middle
  name: 'ftp'
  properties: {
    allow: false
  }
}

resource middleScm 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-04-01' = {
  parent: middle
  name: 'scm'
  properties: {
    allow: false
  }
}

resource downstreamFtp 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-04-01' = {
  parent: downstream
  name: 'ftp'
  properties: {
    allow: false
  }
}

resource downstreamScm 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-04-01' = {
  parent: downstream
  name: 'scm'
  properties: {
    allow: false
  }
}

output middleAppName string = middle.name
output middleUrl string = 'https://${middle.properties.defaultHostName}/'
output downstreamAppName string = downstream.name
output downstreamUrl string = 'https://${downstream.properties.defaultHostName}/'
