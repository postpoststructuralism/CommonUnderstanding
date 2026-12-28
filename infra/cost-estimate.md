# Azure workload cost estimate

Retail Price API snapshot: 2026-12-19. East US 2 unless noted; SQL and AI Search are in Central US. Hourly meters use 730 hours/month; daily/monthly meters use the retail meter unit. USD excludes taxes and usage overages.

| Candidate workload | Selected SKU / meter | Price per hour or billing unit | Projected daily USD | Projected monthly USD | Under $1.10/day? |
|---|---|---:|---:|---:|---|
| App Service | Linux Basic B3 | $0.070/hour | $1.680 | $51.10 | No |
| Azure SQL Database | Standard S2, 50 DTU | $2.42/database-day | $2.420 | $72.60 | No |
| Azure AI Search | Central US Basic, 1 replica x 1 partition | $0.100/hour | $2.400 | $73.00 | No |
| Schwartz classifier VM | Standard_D2ps_v7 + S4 Standard SSD LRS | $0.0978/VM-hour + $1.536/disk-month | $2.398 | $72.93 | No |
| Container Registry | Premium | $1.6666/registry-day | $1.667 | $50.00 | No |
| Azure Front Door | Standard profile + one WAF policy + one custom rule | $35 + $5 + $1/month | $1.367 | $41.00 | No |
| API Management | Developer, 1 unit | $0.070/hour | $1.680 | $51.10 | No |
| App Configuration | Standard, one store | $1.20/store-day | $1.200 | $36.00 | No; approved $1.25 preference exception |
| Foundry model inference | gpt-4.1-mini version 2025-04-14, Global Standard, pay-as-you-go | Token-metered; current model-specific rate not included in this fixed-cost estimate | Variable; no dependable floor | $0 fixed baseline | **Yes; not counted** |
| Log Analytics + Application Insights | PerGB2018, workspace-based | $2.30/GiB ingested | Usage-based; no dependable floor | $0 fixed baseline | **Yes on quiet days; not counted** |
| Blob Storage | Hot LRS, 10 GiB assumption | $0.0208/GiB-month | $0.0069 | $0.21 | **Yes; not counted** |
| Key Vault | Standard, usage-based | No fixed baseline assumed | $0 fixed baseline | $0 fixed baseline | **Yes; not counted** |
| VNet, NSG, NIC | One regional VNet; no NAT Gateway or public IP | No fixed baseline assumed | $0 fixed baseline | $0 fixed baseline | **Yes; not counted** |

The eight counted workloads total $447.73/month. The 10 GiB Blob planning allowance adds approximately $0.21/month, for the approved split-region fixed estimate of $447.94/month. This leaves $2.06 under the $450 USD cap before variable charges. The resource-group budget is CAD 644, based on the refreshed CAD/USD Retail Price API ratio of 1.431493 and the $450 cap. Refresh that conversion and the subscription billing currency immediately before deployment.

The estimate excludes token use, telemetry ingestion, cross-region SQL/Search traffic, Front Door requests and egress, ACR storage/transfer overages, Blob transactions, taxes, and billing-currency changes. Budget alerts do not cap usage. Foundry and telemetry remain natural-usage-only; no scheduled model run or artificial log volume is included.
