param location string
param tags object
param accountName string

resource account 'Microsoft.CognitiveServices/accounts@2026-11-01' = {
  name: accountName
  location: location
  kind: 'OpenAI'
  tags: union(tags, {
    workload: 'foundry-inference'
  })
  sku: {
    name: 'S0'
  }
  properties: {
    customSubDomainName: accountName
    disableLocalAuth: false
    publicNetworkAccess: 'Enabled'
  }
}

resource model 'Microsoft.CognitiveServices/accounts/deployments@2025-06-01' = {
  parent: account
  name: 'gpt-41-mini-0414'
  tags: union(tags, {
    workload: 'foundry-inference'
  })
  sku: {
    name: 'GlobalStandard'
    capacity: 1
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: 'gpt-4.1-mini'
      version: '2025-04-14'
    }
    versionUpgradeOption: 'NoAutoUpgrade'
  }
}

output accountId string = account.id
output endpoint string = account.properties.endpoint
