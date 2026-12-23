// Cosmos DB for NoSQL: account, database and container.
//
// Everything in this file is CONTROL PLANE (Azure Resource Manager). Creating databases and
// containers is a management operation, which is why it lives in the infrastructure and not in
// the app: the app's data role (Built-in Data Contributor) can read and write documents but
// cannot create databases or containers.

@description('Cosmos DB account name (globally unique, lowercase).')
param accountName string

@description('Azure region.')
param location string

@description('Database name.')
param databaseName string

@description('Container name.')
param containerName string

resource account 'Microsoft.DocumentDB/databaseAccounts@2024-11-15' = {
  name: accountName
  location: location
  kind: 'GlobalDocumentDB'
  properties: {
    databaseAccountOfferType: 'Standard'
    locations: [
      {
        locationName: location
        failoverPriority: 0
        isZoneRedundant: false
      }
    ]
    consistencyPolicy: {
      defaultConsistencyLevel: 'Session'
    }
    // Serverless: pay per request, no provisioned throughput. Cheapest option for a POC.
    capabilities: [
      {
        name: 'EnableServerless'
      }
    ]
    // The key security setting: account keys stop working. Every caller must present an
    // Entra ID token AND have a data-plane role assignment (see cosmos-data-roles.bicep).
    disableLocalAuth: true
    // Also block metadata writes (create/delete containers etc.) through the data plane,
    // so such changes can only be made via Resource Manager (this Bicep, the portal, az CLI).
    disableKeyBasedMetadataWriteAccess: true
    minimalTlsVersion: 'Tls12'
    // Public endpoint: identity is the only boundary here. Network isolation (IP firewall or
    // private endpoint) is a separate layer, see docs/10.
    publicNetworkAccess: 'Enabled'
  }
}

resource database 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases@2024-11-15' = {
  parent: account
  name: databaseName
  properties: {
    resource: {
      id: databaseName
    }
  }
}

resource container 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: database
  name: containerName
  properties: {
    resource: {
      id: containerName
      // One partition per user (userId = the oid claim from the token).
      partitionKey: {
        paths: [
          '/userId'
        ]
        kind: 'Hash'
        version: 2
      }
    }
  }
}

output accountName string = account.name

@description('The endpoint the code connects to (Cosmos:Endpoint).')
output endpoint string = account.properties.documentEndpoint
