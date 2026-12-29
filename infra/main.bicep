// Azure resources for lesson 10: Middle API reads and writes Cosmos DB with a user-assigned
// managed identity. No keys, no connection strings, no secrets.
//
// Deploy (see docs/10-azure-resurser.md):
//   az group create --name rg-poc-mi --location swedencentral
//   az deployment group create --resource-group rg-poc-mi --parameters infra/main.bicepparam

targetScope = 'resourceGroup'

@description('Short prefix for all resource names. Lowercase letters and digits.')
@minLength(3)
@maxLength(12)
param namePrefix string = 'pocmi'

@description('Azure region.')
param location string = 'swedencentral'

@description('Optional: your own object ID, to run Middle API locally against Cosmos. Get it with: az ad signed-in-user show --query id -o tsv')
param developerPrincipalId string = ''

// Globally unique names (Cosmos accounts and web apps share a global DNS namespace).
var suffix = uniqueString(resourceGroup().id)

var databaseName = 'poc'
var containerName = 'notes'

module identity 'modules/identity.bicep' = {
  name: 'identity'
  params: {
    name: '${namePrefix}-middle-id'
    location: location
  }
}

module cosmos 'modules/cosmos.bicep' = {
  name: 'cosmos'
  params: {
    accountName: '${namePrefix}-cosmos-${suffix}'
    location: location
    databaseName: databaseName
    containerName: containerName
  }
}

module cosmosDataRoles 'modules/cosmos-data-roles.bicep' = {
  name: 'cosmos-data-roles'
  params: {
    accountName: cosmos.outputs.accountName
    databaseName: databaseName
    managedIdentityPrincipalId: identity.outputs.principalId
    developerPrincipalId: developerPrincipalId
  }
}

module appService 'modules/appservice.bicep' = {
  name: 'appservice'
  params: {
    location: location
    planName: '${namePrefix}-plan'
    middleAppName: '${namePrefix}-middle-${suffix}'
    downstreamAppName: '${namePrefix}-downstream-${suffix}'
    identityId: identity.outputs.id
    identityClientId: identity.outputs.clientId
    cosmosEndpoint: cosmos.outputs.endpoint
  }
}

// Everything you need for the notes sheet (docs/00) and lesson 11.
output managedIdentityClientId string = identity.outputs.clientId
output managedIdentityPrincipalId string = identity.outputs.principalId
output cosmosAccountName string = cosmos.outputs.accountName
output cosmosEndpoint string = cosmos.outputs.endpoint
output middleAppName string = appService.outputs.middleAppName
output middleUrl string = appService.outputs.middleUrl
output downstreamAppName string = appService.outputs.downstreamAppName
output downstreamUrl string = appService.outputs.downstreamUrl
