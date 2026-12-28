targetScope = 'resourceGroup'

param existingAppHostName string
param apiManagementName string
param frontDoorProfileName string
param frontDoorAppOriginGroupName string
param frontDoorAppOriginName string

resource apiManagement 'Microsoft.ApiManagement/service@2024-05-01' existing = {
  name: apiManagementName
}

resource api 'Microsoft.ApiManagement/service/apis@2022-08-01' = {
  parent: apiManagement
  name: 'common-understanding-api'
  properties: union({
    displayName: 'Common Understanding API'
    path: 'api'
    protocols: ['https']
    serviceUrl: 'https://${existingAppHostName}/api'
    subscriptionRequired: false
    subscriptionKeyParameterNames: {
      header: 'Ocp-Apim-Subscription-Key'
      query: 'subscription-key'
    }
  }, {
    // Returned by the live API but not yet modeled by the Bicep type catalog.
    isAgent: false
  })
}

resource frontDoorProfile 'Microsoft.Cdn/profiles@2026-10-01' existing = {
  name: frontDoorProfileName
}

resource appOriginGroup 'Microsoft.Cdn/profiles/originGroups@2026-10-01' existing = {
  parent: frontDoorProfile
  name: frontDoorAppOriginGroupName
}

resource appOrigin 'Microsoft.Cdn/profiles/originGroups/origins@2026-10-01' = {
  parent: appOriginGroup
  name: frontDoorAppOriginName
  properties: {
    hostName: existingAppHostName
    originHostHeader: existingAppHostName
    httpPort: 80
    httpsPort: 443
    priority: 1
    weight: 1000
    enabledState: 'Enabled'
    certificateNameCheckValidationMode: 'OriginHostname'
    enforceCertificateNameCheck: true
  }
}
