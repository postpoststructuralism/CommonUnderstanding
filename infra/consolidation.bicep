targetScope = 'subscription'

param existingAppResourceGroup string = 'CommonUnderstanding'
param existingAppName string = 'common-understanding-v2'
param existingAppHostName string = 'common-understanding-v2.azurewebsites.net'
param existingAppPrincipalId string = '2750b4e9-8315-4a72-9bb7-bcbefb51490d'
param searchResourceGroup string = 'rg-common-understanding-dev-bb19'
param searchServiceName string = 'srch-cu-central-7f31'
param searchIndexName string = 'public-social-arguments'
param appConfigurationStoreName string = 'appc-cumilestone-e2-7f31'
param appServicePlanName string = 'common-understanding-v2-plan'
param appServiceNetworkName string = 'vnet-common-understanding-existing-eus'
param classifierVnetName string = 'vnet-common-understanding-dev-bb19'
param classifierNsgName string = 'nsg-common-understanding-dev-bb19'
param apiManagementName string = 'apim-common-understanding-dev-bb19'
param frontDoorProfileName string = 'afd-common-understanding-dev-bb19'
param frontDoorAppOriginGroupName string = 'app-origin-group'
param frontDoorAppOriginName string = 'app-service-origin'

resource existingAppRg 'Microsoft.Resources/resourceGroups@2023-07-01' existing = {
  name: existingAppResourceGroup
}

module existingAppTags './modules/existing-app-tags.bicep' = {
  name: 'existing-app-tags'
  scope: existingAppRg
  params: {
    siteName: existingAppName
  }
}

module existingAppPlan './modules/existing-app-service-plan.bicep' = {
  name: 'existing-app-service-plan'
  scope: existingAppRg
  params: {
    planName: appServicePlanName
    location: 'eastus'
  }
}

module existingAppNetwork './modules/existing-app-network.bicep' = {
  name: 'existing-app-network'
  scope: resourceGroup(searchResourceGroup)
  params: {
    location: 'eastus'
    tags: {
      purpose: 'startup-credit-milestone'
      environment: 'common-understanding-dev-bb19'
    }
    appVnetName: appServiceNetworkName
    classifierVnetName: classifierVnetName
    classifierNsgName: classifierNsgName
  }
}

module existingAppVnetIntegration './modules/existing-app-vnet-integration.bicep' = {
  name: 'existing-app-vnet-integration'
  scope: existingAppRg
  params: {
    appName: existingAppName
    appSubnetId: existingAppNetwork.outputs.appServiceSubnetId
  }
}

module searchReader './modules/existing-app-search-reader.bicep' = {
  name: 'existing-app-search-reader'
  scope: resourceGroup(searchResourceGroup)
  params: {
    searchServiceName: searchServiceName
    searchIndexName: searchIndexName
    applicationPrincipalId: existingAppPrincipalId
  }
}

module repointAppOrigins './modules/repoint-existing-app-origins.bicep' = {
  name: 'repoint-existing-app-origins'
  scope: resourceGroup(searchResourceGroup)
  params: {
    existingAppHostName: existingAppHostName
    apiManagementName: apiManagementName
    frontDoorProfileName: frontDoorProfileName
    frontDoorAppOriginGroupName: frontDoorAppOriginGroupName
    frontDoorAppOriginName: frontDoorAppOriginName
  }
}

output existingAppResourceId string = resourceId(existingAppResourceGroup, 'Microsoft.Web/sites', existingAppName)
output existingAppUrl string = 'https://${existingAppHostName}'

module appConfigurationReader './modules/existing-app-configuration-reader.bicep' = {
  name: 'existing-app-configuration-reader'
  scope: resourceGroup(searchResourceGroup)
  params: {
    storeName: appConfigurationStoreName
    applicationPrincipalId: existingAppPrincipalId
  }
}

module costReaders './modules/existing-app-cost-reader.bicep' = [for group in [existingAppResourceGroup, searchResourceGroup]: {
  name: 'existing-app-cost-reader-${group}'
  scope: resourceGroup(group)
  params: {
    applicationPrincipalId: existingAppPrincipalId
  }
}]
