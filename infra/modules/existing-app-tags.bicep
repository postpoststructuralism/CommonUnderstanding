param siteName string
param workloadName string = 'app-service'
param purpose string = 'startup-credit-milestone'

resource site 'Microsoft.Web/sites@2024-11-01' existing = {
  name: siteName
}

resource siteTags 'Microsoft.Resources/tags@2021-04-01' = {
  name: 'default'
  scope: site
  properties: {
    tags: union(site.?tags ?? {}, {
      workload: workloadName
      purpose: purpose
    })
  }
}

output siteId string = site.id
output siteHostName string = site.properties.defaultHostName
