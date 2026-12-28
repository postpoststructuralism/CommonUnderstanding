targetScope = 'resourceGroup'

param planName string = 'common-understanding-v2-plan'
param location string = 'eastus'

resource plan 'Microsoft.Web/serverfarms@2024-11-01' = {
  name: planName
  location: location
  kind: 'linux'
  tags: {
    workload: 'app-service'
    purpose: 'startup-credit-milestone'
  }
  sku: {
    name: 'B3'
    tier: 'Basic'
    size: 'B3'
    family: 'B'
    capacity: 1
  }
  properties: {
    reserved: true
    perSiteScaling: false
    maximumElasticWorkerCount: 1
    zoneRedundant: false
    hyperV: false
    elasticScaleEnabled: false
    asyncScalingEnabled: false
  }
}
