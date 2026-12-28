param location string
param tags object
param planName string
param appName string
param azdServiceName string
param containerImage string
param registryLoginServer string
param databaseFqdn string
param databaseName string
param searchEndpoint string
param appConfigurationEndpoint string
param enableAppConfiguration bool
param blobEndpoint string
param foundryEndpoint string
param keyVaultName string
param appInsightsConnectionString string
param classifierEndpoint string
param appServiceSubnetId string
param apiManagementPublicIpAddress string
param usdToBillingCurrency string

var planTags = union(tags, {
  workload: 'app-service'
})
var appTags = union(planTags, {
  'azd-service-name': azdServiceName
})
var apiManagementIpRestrictions = empty(apiManagementPublicIpAddress) ? [] : [
  {
    name: 'Allow-API-Management-Public-IP'
    priority: 110
    action: 'Allow'
    ipAddress: '${apiManagementPublicIpAddress}/32'
  }
]

var sqlConnectionString = 'Server=tcp:${databaseFqdn},1433;Database=${databaseName};Encrypt=True;TrustServerCertificate=False;Authentication=Active Directory Managed Identity;Connection Timeout=30;'

resource plan 'Microsoft.Web/serverfarms@2024-11-01' = {
  name: planName
  location: location
  tags: planTags
  kind: 'linux'
  sku: {
    name: 'B3'
    tier: 'Basic'
    size: 'B3'
    family: 'B'
    capacity: 1
  }
  properties: {
    reserved: true
  }
}

resource app 'Microsoft.Web/sites@2024-11-01' = {
  name: appName
  location: location
  tags: appTags
  kind: 'app,linux,container'
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    virtualNetworkSubnetId: appServiceSubnetId
    siteConfig: {
      alwaysOn: true
      acrUseManagedIdentityCreds: true
      ftpsState: 'Disabled'
      healthCheckPath: '/health'
      http20Enabled: true
      ipSecurityRestrictions: concat([
        {
          name: 'Allow-Azure-Front-Door'
          priority: 100
          action: 'Allow'
          tag: 'ServiceTag'
          ipAddress: 'AzureFrontDoor.Backend'
        }
        {
          name: 'Allow-API-Management-Service-Tag'
          priority: 120
          action: 'Allow'
          tag: 'ServiceTag'
          ipAddress: 'ApiManagement'
        }
      ], apiManagementIpRestrictions)
      ipSecurityRestrictionsDefaultAction: 'Deny'
      linuxFxVersion: 'DOCKER|${containerImage}'
      minTlsVersion: '1.2'
      appSettings: [
        { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
        { name: 'DatabaseProvider', value: 'SqlServer' }
        { name: 'ConnectionStrings__DefaultConnection', value: sqlConnectionString }
        { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: appInsightsConnectionString }
        { name: 'AzureFoundry__Endpoint', value: foundryEndpoint }
        { name: 'AzureFoundry__ModelId', value: 'gpt-41-mini-0414' }
        { name: 'AzureFoundry__SecondaryModelId', value: 'gpt-41-mini-0414' }
        { name: 'AzureFoundry__ProModelId', value: 'gpt-41-mini-0414' }
        { name: 'AzureFoundry__UseSecondaryFallback', value: 'false' }
        {
          name: 'AzureFoundry__ApiKey'
          value: '@Microsoft.KeyVault(VaultName=${keyVaultName};SecretName=foundry-api-key)'
        }
        { name: 'AzureAppConfiguration__Endpoint', value: appConfigurationEndpoint }
        { name: 'AzureAppConfiguration__Enabled', value: string(enableAppConfiguration) }
        { name: 'AzureAISearch__Endpoint', value: searchEndpoint }
        { name: 'BlobStorage__ServiceUri', value: blobEndpoint }
        { name: 'SchwartzClassifier__Endpoint', value: classifierEndpoint }
        { name: 'CostManagement__DailyFloorCheck__Enabled', value: 'true' }
        { name: 'CostManagement__DailyFloorCheck__SubscriptionId', value: subscription().subscriptionId }
        { name: 'CostManagement__DailyFloorCheck__ResourceGroupName', value: resourceGroup().name }
        { name: 'CostManagement__DailyFloorCheck__FloorUsd', value: '1.05' }
        { name: 'CostManagement__DailyFloorCheck__BillingCurrency', value: 'CAD' }
        { name: 'CostManagement__DailyFloorCheck__UsdToBillingCurrency', value: usdToBillingCurrency }
        { name: 'CostManagement__DailyFloorCheck__RunHourUtc', value: '12' }
        { name: 'DOCKER_REGISTRY_SERVER_URL', value: 'https://${registryLoginServer}' }
        { name: 'WEBSITES_PORT', value: '8080' }
      ]
    }
  }
}

resource scmAuth 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2023-12-01' = {
  parent: app
  name: 'scm'
  properties: {
    allow: true
  }
}

resource ftpAuth 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2023-12-01' = {
  parent: app
  name: 'ftp'
  properties: {
    allow: false
  }
}

output appId string = app.id
output principalId string = app.identity.principalId
output defaultHostName string = app.properties.defaultHostName
output possibleOutboundIpAddresses string = app.properties.possibleOutboundIpAddresses
