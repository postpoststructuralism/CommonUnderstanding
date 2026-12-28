# Startup-credit workload summary

The original `common-understanding-v2` app is the only App Service. Front Door and API Management serve its populated graph. The original database and connection string are unchanged. Estimates below are USD, not verified sponsorship credit spend.

| Workload | Live SKU | Function in the consolidated app | Projected daily cost |
|---|---|---|---:|
| App Service | East US Linux Basic B3 | Hosts the .NET app, API and scheduled cost check. | $1.608 |
| Azure SQL Database | Central US General Purpose serverless, 0.5–2 vCores | Stores the populated graph and application data. It can idle-pause and has no guaranteed daily minimum. | Variable |
| Azure AI Search | Central US Basic, 1 replica, 1 partition | Ranks candidates for Related Public Arguments; the current feed checks visibility. | $2.400 |
| Schwartz classifier VM | East US 2 Standard_D2ps_v7, 32 GiB Standard SSD LRS | Computes Schwartz value vectors through private VNet peering. | $2.398 |
| Container Registry | Premium | Stores the ARM64 classifier image used by the VM. | $1.667 |
| Azure Front Door | Standard with WAF | Serves the web app and routes `/api/*` through API Management. | $1.367 |
| API Management | Developer, 1 unit | Rate-limits and proxies API calls to the populated app. | $1.680 |
| App Configuration | Standard | Supplies feature flags and the containment setting via managed identity. | $1.200 |

The separate S2 is unused by the live app, costs an estimated $2.42/day, and is excluded from qualification reporting. Converting the populated database in place to S2 at the same estimated rate and then removing the unused database are separate approval decisions. The seven non-SQL estimates total about $12.32/day before variable charges. Blob, Foundry, and telemetry are not counted.

The [cost report](scripts/Get-WorkloadCostReport.ps1) checks both resource groups and the hosted check logs the previous UTC day's results. Through December 20 UTC, App Configuration showed a two-day billing streak; SQL, AI Search, the classifier, ACR, Front Door and API Management showed one day each; App Service showed zero before the B3 resize. These observations do not establish eligibility or an eight-workload 60-day streak. The existing CAD 644 budget covers only the milestone group; the proposed two-group alert changes have not been applied.
