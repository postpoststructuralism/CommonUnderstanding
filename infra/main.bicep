targetScope = 'subscription'

@minLength(1)
@maxLength(64)
param environmentName string

@minLength(1)
param location string

@allowed(['rg-common-understanding-dev-bb19'])
param resourceGroupName string
param databaseLocation string
param searchLocation string
param sessionId string
param deployedBy string
param createdAt string
param tenantId string
param apimPublisherEmail string
param budgetContactEmail string
param sqlAdminObjectId string
param sqlAdminDisplayName string
param deployerObjectId string
@secure()
param vmAdminPublicKey string
param vmAdminUsername string
@allowed(['true', 'false'])
param enableDeployerAcrPush string = 'true'
@allowed(['true', 'false'])
param appConfigurationValuesEnabled string = 'false'
@allowed(['true', 'false'])
param enableDeployerAppConfigurationDataOwner string = 'true'
param budgetAmountCad int = 644
param budgetStartDate string = '2026-12-01T00:00:00Z'
param budgetEndDate string = '2027-12-31T00:00:00Z'
param budgetContactRole string = 'Owner'

param existingAppResourceGroupName string = 'CommonUnderstanding'
param existingAppName string = 'common-understanding-v2'
param sqlServerName string
param sqlDatabaseName string
param searchServiceName string
param vmName string
param vmNicName string
param vmNsgName string
param vnetName string
param acrName string
param frontDoorProfileName string
param frontDoorEndpointName string
param wafPolicyName string
param apimName string
param appConfigurationName string
param storageAccountName string
param logAnalyticsName string
param appInsightsName string
param foundryAccountName string
param keyVaultName string
param budgetName string

var tags = {
  'azd-env-name': environmentName
  'app-onboard-skill': 'true'
  'app-onboard-session-id': sessionId
  'created-at': createdAt
  environment: environmentName
  'deployed-by': deployedBy
  purpose: 'startup-credit-milestone'
  workload: 'common-understanding-milestone'
}

resource rg 'Microsoft.Resources/resourceGroups@2023-07-01' = {
  name: resourceGroupName
  location: location
  tags: tags
}

resource existingApp 'Microsoft.Web/sites@2024-11-01' existing = {
  scope: resourceGroup(existingAppResourceGroupName)
  name: existingAppName
}

module network './modules/network.bicep' = {
  name: 'network'
  scope: rg
  params: {
    location: location
    tags: tags
    vnetName: vnetName
    nsgName: vmNsgName
  }
}

module registry './modules/container-registry.bicep' = {
  name: 'container-registry'
  scope: rg
  params: {
    location: location
    tags: tags
    registryName: acrName
  }
}

module database './modules/sql-database.bicep' = {
  name: 'sql-database'
  scope: rg
  params: {
    location: databaseLocation
    tags: tags
    serverName: sqlServerName
    databaseName: sqlDatabaseName
    tenantId: tenantId
    administratorObjectId: sqlAdminObjectId
    administratorDisplayName: sqlAdminDisplayName
  }
}

module search './modules/ai-search.bicep' = {
  name: 'ai-search'
  scope: rg
  params: {
    location: searchLocation
    tags: tags
    serviceName: searchServiceName
  }
}

module classifier './modules/classifier-vm.bicep' = {
  name: 'classifier-vm'
  scope: rg
  params: {
    location: location
    tags: tags
    vmName: vmName
    nicName: vmNicName
    subnetId: network.outputs.classifierSubnetId
    adminPublicKey: vmAdminPublicKey
    adminUsername: vmAdminUsername
  }
}

module appConfiguration './modules/app-configuration.bicep' = {
  name: 'app-configuration'
  scope: rg
  params: {
    location: location
    tags: tags
    storeName: appConfigurationName
    deployFeatureSettings: bool(appConfigurationValuesEnabled)
  }
}

module storage './modules/storage.bicep' = {
  name: 'storage'
  scope: rg
  params: {
    location: location
    tags: tags
    accountName: storageAccountName
  }
}

module observability './modules/observability.bicep' = {
  name: 'observability'
  scope: rg
  params: {
    location: location
    tags: tags
    workspaceName: logAnalyticsName
    appInsightsName: appInsightsName
  }
}

module foundry './modules/foundry.bicep' = {
  name: 'foundry'
  scope: rg
  params: {
    location: location
    tags: tags
    accountName: foundryAccountName
  }
}

module keyVault './modules/key-vault.bicep' = {
  name: 'key-vault'
  scope: rg
  params: {
    location: location
    tags: tags
    vaultName: keyVaultName
  }
}

module apiManagement './modules/api-management.bicep' = {
  name: 'api-management'
  scope: rg
  params: {
    location: location
    tags: tags
    serviceName: apimName
    backendHostName: existingApp.properties.defaultHostName
    publisherEmail: apimPublisherEmail
  }
}

module frontDoor './modules/front-door.bicep' = {
  name: 'front-door'
  scope: rg
  params: {
    profileName: frontDoorProfileName
    endpointName: frontDoorEndpointName
    wafPolicyName: wafPolicyName
    tags: tags
    appHostName: existingApp.properties.defaultHostName
    apiHostName: apiManagement.outputs.gatewayHostName
  }
}

module budget './modules/budget.bicep' = {
  name: 'budget'
  scope: rg
  params: {
    budgetName: budgetName
    amount: budgetAmountCad
    startDate: budgetStartDate
    endDate: budgetEndDate
    contactRole: budgetContactRole
    contactEmail: budgetContactEmail
  }
}

module roleAssignments './modules/role-assignments.bicep' = {
  name: 'role-assignments'
  scope: rg
  params: {
    registryName: acrName
    appConfigurationName: appConfigurationName
    storageAccountName: storageAccountName
    keyVaultName: keyVaultName
    appPrincipalId: existingApp.identity.principalId
    vmPrincipalId: classifier.outputs.principalId
    deployerObjectId: deployerObjectId
    enableDeployerAcrPush: bool(enableDeployerAcrPush)
    enableDeployerAppConfigurationDataOwner: bool(enableDeployerAppConfigurationDataOwner)
  }
}

output resourceGroupName string = rg.name
output appServiceUrl string = 'https://${existingApp.properties.defaultHostName}'
output frontDoorUrl string = 'https://${frontDoor.outputs.endpointHostName}'
output classifierPrivateIp string = classifier.outputs.privateIp
output sqlServerFqdn string = database.outputs.fullyQualifiedDomainName
output AZURE_RESOURCE_GROUP string = rg.name
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = registry.outputs.loginServer
output AZURE_KEY_VAULT_NAME string = keyVaultName
output APP_CONFIGURATION_NAME string = appConfigurationName
output SERVICE_WEB_NAME string = existingAppName
output SQL_SERVER string = sqlServerName
output SQL_DATABASE string = sqlDatabaseName
output APP_URL string = 'https://${existingApp.properties.defaultHostName}'
output FRONT_DOOR_URL string = 'https://${frontDoor.outputs.endpointHostName}'
output CLASSIFIER_PRIVATE_IP string = classifier.outputs.privateIp
output AZURE_CONTAINER_REGISTRY_NAME string = acrName
output VM_NAME string = vmName
