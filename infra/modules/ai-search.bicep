param location string
param tags object
param serviceName string

resource search 'Microsoft.Search/searchServices@2026-11-01' = {
  name: serviceName
  location: location
  tags: union(tags, {
    workload: 'ai-search'
  })
  sku: {
    name: 'basic'
  }
  properties: {
    disableLocalAuth: true
    partitionCount: 1
    publicNetworkAccess: 'enabled'
    replicaCount: 1
  }
}

output searchId string = search.id
output endpoint string = search.properties.endpoint
