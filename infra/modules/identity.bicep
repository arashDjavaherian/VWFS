// User-assigned managed identity for Middle API.
//
// "User-assigned" means the identity is its own Azure resource with its own lifecycle:
// it is created first, then attached to the App Service, and it survives if the app is deleted.
// That makes it possible to grant roles (and create the federated credential in Entra)
// before the app even exists.

@description('Name of the managed identity.')
param name string

@description('Azure region.')
param location string

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: name
  location: location
}

@description('Resource ID. Used to attach the identity to the App Service.')
output id string = identity.id

@description('Client ID (application ID). Used by CODE to pick this identity (ManagedIdentityClientId).')
output clientId string = identity.properties.clientId

@description('Principal ID (object ID). Used in ROLE ASSIGNMENTS and the federated credential.')
output principalId string = identity.properties.principalId
