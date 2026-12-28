targetScope = 'resourceGroup'

param searchServiceName string
param searchIndexName string
param applicationPrincipalId string

var searchIndexDataReaderRoleId = '1407120a-92aa-4202-b7e9-c0e197c71c8f'

resource searchService 'Microsoft.Search/searchServices@2025-05-01' existing = {
  name: searchServiceName
}

resource publicArgumentsIndex 'Microsoft.Search/searchServices/indexes@2025-05-01' existing = {
  name: searchIndexName
  parent: searchService
}

resource applicationSearchReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(publicArgumentsIndex.id, applicationPrincipalId, searchIndexDataReaderRoleId)
  scope: publicArgumentsIndex
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', searchIndexDataReaderRoleId)
    principalId: applicationPrincipalId
    principalType: 'ServicePrincipal'
  }
}
