param location string
param tags object
param serverName string
param databaseName string
param tenantId string
param administratorObjectId string
param administratorDisplayName string

resource server 'Microsoft.Sql/servers@2025-01-01' = {
  name: serverName
  location: location
  tags: union(tags, {
    workload: 'azure-sql-database'
  })
  properties: {
    administrators: {
      administratorType: 'ActiveDirectory'
      principalType: 'User'
      login: administratorDisplayName
      sid: administratorObjectId
      tenantId: tenantId
      azureADOnlyAuthentication: true
    }
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

resource database 'Microsoft.Sql/servers/databases@2025-01-01' = {
  parent: server
  name: databaseName
  location: location
  tags: union(tags, {
    workload: 'azure-sql-database'
  })
  sku: {
    name: 'S2'
    tier: 'Standard'
    capacity: 50
  }
  properties: {
    readScale: 'Disabled'
    requestedBackupStorageRedundancy: 'Local'
    zoneRedundant: false
  }
}

output serverId string = server.id
output databaseId string = database.id
output fullyQualifiedDomainName string = server.properties.fullyQualifiedDomainName
