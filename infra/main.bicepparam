using './main.bicep'

param namePrefix = 'pocmi'
param location = 'swedencentral'

// Your own object ID (az ad signed-in-user show --query id -o tsv), so Middle API can reach
// Cosmos when you run it locally. Leave empty to skip.
param developerPrincipalId = ''
