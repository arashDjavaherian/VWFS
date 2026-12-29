// Cosmos DB DATA-PLANE role assignments: "who may read and write documents".
//
// These are NOT regular Azure RBAC role assignments (Microsoft.Authorization/roleAssignments,
// the "Access control (IAM)" blade). Cosmos DB for NoSQL has its own role system for data:
// sqlRoleDefinitions + sqlRoleAssignments, child resources of the account. Giving someone
// "Contributor" or "Cosmos DB Account Contributor" in IAM does NOT let them read a single document.
// The Azure portal cannot manage these assignments: use Bicep, az CLI or PowerShell.

@description('Name of the existing Cosmos DB account.')
param accountName string

@description('Database the assignments are scoped to.')
param databaseName string

@description('Principal (object) ID of Middle API\'s user-assigned managed identity.')
param managedIdentityPrincipalId string

@description('Optional: object ID of the developer who runs Middle API locally. Empty = no assignment.')
param developerPrincipalId string = ''

// Built-in role definitions exist on every account with these fixed IDs:
//   00000000-0000-0000-0000-000000000001  Cosmos DB Built-in Data Reader
//   00000000-0000-0000-0000-000000000002  Cosmos DB Built-in Data Contributor (read + write documents)
var dataContributorRoleId = '00000000-0000-0000-0000-000000000002'

resource account 'Microsoft.DocumentDB/databaseAccounts@2024-11-15' existing = {
  name: accountName
}

var roleDefinitionId = '${account.id}/sqlRoleDefinitions/${dataContributorRoleId}'

// Least privilege: scope to the database, not the whole account ('/').
var databaseScope = '${account.id}/dbs/${databaseName}'

// Middle API as a SERVICE may read and write, regardless of which user is calling.
// Which user may do what is decided by Middle API's own policies (Middle.Reader / Middle.Writer).
resource managedIdentityAssignment 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-11-15' = {
  parent: account
  // The name must be a GUID. guid() gives the same value on every deployment, so re-running is safe.
  name: guid(account.id, databaseScope, dataContributorRoleId, managedIdentityPrincipalId)
  properties: {
    roleDefinitionId: roleDefinitionId
    principalId: managedIdentityPrincipalId
    scope: databaseScope
  }
}

// Locally there is no managed identity: Middle API runs as the developer, so the developer's
// account stands in for the service and needs the same role. Never do this in production.
resource developerAssignment 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-11-15' = if (!empty(developerPrincipalId)) {
  parent: account
  name: guid(account.id, databaseScope, dataContributorRoleId, developerPrincipalId)
  properties: {
    roleDefinitionId: roleDefinitionId
    principalId: developerPrincipalId
    scope: databaseScope
  }
}
