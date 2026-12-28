param location string
param tags object
param vnetName string
param nsgName string

var classifierTags = union(tags, {
  workload: 'schwartz-classifier'
})

resource classifierNsg 'Microsoft.Network/networkSecurityGroups@2024-07-01' = {
  name: nsgName
  location: location
  tags: classifierTags
  properties: {
    securityRules: [
      {
        name: 'Allow-App-Service-Classifier-Api'
        properties: {
          access: 'Allow'
          direction: 'Inbound'
          priority: 100
          protocol: 'Tcp'
          sourceAddressPrefix: '10.50.0.0/26'
          sourcePortRange: '*'
          destinationAddressPrefix: '10.50.1.0/24'
          destinationPortRange: '8080'
        }
      }
    ]
  }
}

resource vnet 'Microsoft.Network/virtualNetworks@2024-07-01' = {
  name: vnetName
  location: location
  tags: classifierTags
  properties: {
    addressSpace: {
      addressPrefixes: [
        '10.50.0.0/16'
      ]
    }
    subnets: [
      {
        name: 'appservice'
        properties: {
          addressPrefix: '10.50.0.0/26'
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
      {
        name: 'classifier'
        properties: {
          addressPrefix: '10.50.1.0/24'
          networkSecurityGroup: {
            id: classifierNsg.id
          }
        }
      }
    ]
  }
}

output appServiceSubnetId string = resourceId('Microsoft.Network/virtualNetworks/subnets', vnetName, 'appservice')
output classifierSubnetId string = resourceId('Microsoft.Network/virtualNetworks/subnets', vnetName, 'classifier')
