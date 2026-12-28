targetScope = 'resourceGroup'

param appName string = 'common-understanding-v2'
param appSubnetId string

resource app 'Microsoft.Web/sites@2024-11-01' existing = {
  name: appName
}

resource virtualNetworkConfig 'Microsoft.Web/sites/networkConfig@2024-11-01' = {
  parent: app
  name: 'virtualNetwork'
  properties: {
    subnetResourceId: appSubnetId
    swiftSupported: true
  }
}
