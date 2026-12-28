param serverName string
param outboundIpAddresses array

resource server 'Microsoft.Sql/servers@2025-01-01' existing = {
  name: serverName
}

resource appServiceFirewallRules 'Microsoft.Sql/servers/firewallRules@2021-11-01' = [
  for (address, index) in outboundIpAddresses: {
    parent: server
    name: 'appservice-egress-${index}'
    properties: {
      startIpAddress: trim(address)
      endIpAddress: trim(address)
    }
  }
]
