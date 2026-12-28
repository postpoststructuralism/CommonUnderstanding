targetScope = 'resourceGroup'

param location string = 'eastus'
param tags object = {
  purpose: 'startup-credit-milestone'
  environment: 'common-understanding-dev-bb19'
}
param appVnetName string = 'vnet-common-understanding-existing-eus'
param classifierVnetName string = 'vnet-common-understanding-dev-bb19'
param classifierNsgName string = 'nsg-common-understanding-dev-bb19'

var appServiceSubnetPrefix = '10.51.0.0/26'
var classifierSubnetPrefix = '10.50.1.0/24'

resource appVnet 'Microsoft.Network/virtualNetworks@2024-07-01' = {
  name: appVnetName
  location: location
  tags: union(tags, {
    workload: 'app-service-network'
  })
  properties: {
    addressSpace: {
      addressPrefixes: ['10.51.0.0/16']
    }
    subnets: [
      {
        name: 'appservice'
        properties: {
          addressPrefix: appServiceSubnetPrefix
          delegations: [
            {
              name: 'appservice-delegation'
              properties: {
                serviceName: 'Microsoft.Web/serverFarms'
              }
            }
          ]
        }
      }
    ]
  }
}

resource classifierVnet 'Microsoft.Network/virtualNetworks@2024-07-01' existing = {
  name: classifierVnetName
}

resource classifierNsg 'Microsoft.Network/networkSecurityGroups@2024-07-01' existing = {
  name: classifierNsgName
}

resource appToClassifierPeering 'Microsoft.Network/virtualNetworks/virtualNetworkPeerings@2024-07-01' = {
  parent: appVnet
  name: 'to-classifier-eastus2'
  properties: {
    remoteVirtualNetwork: {
      id: classifierVnet.id
    }
    allowVirtualNetworkAccess: true
    allowForwardedTraffic: false
    allowGatewayTransit: false
    useRemoteGateways: false
  }
}

resource classifierToAppPeering 'Microsoft.Network/virtualNetworks/virtualNetworkPeerings@2024-07-01' = {
  parent: classifierVnet
  name: 'to-existing-app-eastus'
  properties: {
    remoteVirtualNetwork: {
      id: appVnet.id
    }
    allowVirtualNetworkAccess: true
    allowForwardedTraffic: false
    allowGatewayTransit: false
    useRemoteGateways: false
  }
}

resource allowExistingAppClassifierApi 'Microsoft.Network/networkSecurityGroups/securityRules@2024-07-01' = {
  parent: classifierNsg
  name: 'Allow-Existing-App-Classifier-Api'
  properties: {
    access: 'Allow'
    direction: 'Inbound'
    priority: 110
    protocol: 'Tcp'
    sourceAddressPrefix: appServiceSubnetPrefix
    sourcePortRange: '*'
    destinationAddressPrefix: classifierSubnetPrefix
    destinationPortRange: '8080'
  }
}

output appServiceSubnetId string = '${appVnet.id}/subnets/appservice'
