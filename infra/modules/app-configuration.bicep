param location string
param tags object
param storeName string
param deployFeatureSettings bool = false

resource store 'Microsoft.AppConfiguration/configurationStores@2024-06-01' = {
  name: storeName
  location: location
  tags: union(tags, {
    workload: 'app-configuration'
  })
  sku: {
    name: 'standard'
  }
  properties: {
    disableLocalAuth: true
    dataPlaneProxy: {
      authenticationMode: 'Pass-through'
    }
    publicNetworkAccess: 'Enabled'
  }
}

var featureSettings = [
  { key: 'FeatureManagement:ConversationShell', value: 'true' }
  { key: 'FeatureManagement:UnderstandingGraph', value: 'true' }
  { key: 'FeatureManagement:Discovery', value: 'true' }
  { key: 'FeatureManagement:SocialDebate', value: 'true' }
  { key: 'FeatureManagement:SocialVoting', value: 'true' }
  { key: 'FeatureManagement:SocialArgumentChains', value: 'true' }
  { key: 'FeatureManagement:SocialReputation', value: 'true' }
  { key: 'FeatureManagement:SocialFeed', value: 'true' }
  { key: 'FeatureManagement:WidgetComments', value: 'true' }
  { key: 'FeatureManagement:Provenance', value: 'true' }
  { key: 'FeatureManagement:EmergentConclusions', value: 'true' }
  { key: 'FeatureManagement:Steelmanning', value: 'true' }
  { key: 'FeatureManagement:DecisionSupport', value: 'true' }
  { key: 'FeatureManagement:MultiUserConvergence', value: 'true' }
  { key: 'FeatureManagement:ComparativeAnalysis', value: 'true' }
  { key: 'FeatureManagement:LiteratureCorpus', value: 'true' }
  { key: 'FeatureManagement:BaselineContent', value: 'true' }
  { key: 'FeatureManagement:RecommendationEngine', value: 'true' }
  { key: 'FeatureManagement:AgentTools', value: 'true' }
  { key: 'AnalyticalContainment:Enabled', value: 'true' }
  { key: 'AppConfiguration:Sentinel', value: '1' }
]

resource configurationValues 'Microsoft.AppConfiguration/configurationStores/keyValues@2024-06-01' = [for setting in featureSettings: if (deployFeatureSettings) {
  parent: store
  name: setting.key
  properties: {
    contentType: 'text/plain'
    value: setting.value
    tags: {
      workload: 'app-configuration'
      purpose: 'startup-credit-milestone'
    }
  }
}]

output storeId string = store.id
output endpoint string = store.properties.endpoint
