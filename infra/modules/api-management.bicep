param location string
param tags object
param serviceName string
param backendHostName string
param publisherEmail string

resource service 'Microsoft.ApiManagement/service@2024-05-01' = {
  name: serviceName
  location: location
  tags: union(tags, {
    workload: 'api-management'
  })
  sku: {
    name: 'Developer'
    capacity: 1
  }
  properties: {
    publisherEmail: publisherEmail
    publisherName: 'Common Understanding'
    publicNetworkAccess: 'Enabled'
    virtualNetworkType: 'None'
  }
}

resource api 'Microsoft.ApiManagement/service/apis@2022-08-01' = {
  parent: service
  name: 'common-understanding-api'
  properties: {
    displayName: 'Common Understanding API'
    path: 'api'
    protocols: [
      'https'
    ]
    serviceUrl: 'https://${backendHostName}/api'
    subscriptionRequired: false
  }
}

var proxyMethods = [
  'GET'
  'HEAD'
  'OPTIONS'
  'POST'
  'PUT'
  'PATCH'
  'DELETE'
]

resource proxyOperations 'Microsoft.ApiManagement/service/apis/operations@2022-08-01' = [
  for method in proxyMethods: {
    parent: api
    name: toLower(method)
    properties: {
      displayName: 'Proxy ${method} API requests'
      method: method
      urlTemplate: '/{*path}'
      templateParameters: [
        {
          name: 'path'
          required: false
          type: 'string'
        }
      ]
    }
  }
]

resource apiPolicy 'Microsoft.ApiManagement/service/apis/policies@2022-08-01' = {
  parent: api
  name: 'policy'
  properties: {
    format: 'rawxml'
    value: '<policies><inbound><base /><rate-limit-by-key calls="600" renewal-period="60" counter-key="@(context.Request.IpAddress)" /></inbound><backend><base /></backend><outbound><base /></outbound><on-error><base /></on-error></policies>'
  }
}

output serviceId string = service.id
output gatewayHostName string = '${serviceName}.azure-api.net'
