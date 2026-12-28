# Startup-credit milestone infrastructure

This Bicep/AZD scaffold manages the active split-region milestone environment in `rg-common-understanding-dev-bb19`: SQL and AI Search in Central US, with other services in East US 2. The milestone resource group is separate from populated App Service `common-understanding-v2` and its production SQL database in `CommonUnderstanding`.

The first East US attempt failed and was torn down. The approved split-region deployment is complete: the new Central US SQL S2 database is migrated, the WAF is associated, 21 App Configuration settings and the Foundry Key Vault reference are configured, and the web image is live behind Front Door. Front Door `/health`, `/`, `/api/feed?limit=1`, and the APIM-forwarded schema endpoint returned HTTP 200. App Service allows only APIM's exact `/32` in addition to the service-tag rules and retains deny-all. The classifier passed health and sample classification checks on its private VM. Temporary ACR Push and App Configuration Data Owner roles were removed and verified absent. Production App Service and SQL data/schema remain unchanged; only the production SQL free-limit setting was separately changed to paid serverless by user request. The milestone group is active and billable.

## One-app consolidation — live

Front Door and API Management now serve the existing, populated `common-understanding-v2` app on B3. The duplicate App Service and its plan were removed after cutover. The app reaches the classifier over private VNet peering, reads feature settings from the existing App Configuration store using its managed identity, and runs the two-group cost monitor. The original SQL database remains in place; the unused S2 remains billable and is excluded from the default cost report. The isolated deployment described above is historical.

The local `azure.yaml` now exposes one native .NET 9 service, `web`, for the existing app, using explicit `resourceName` and `resourceGroup` values so AZD does not require service-tag discovery. `infra/main.bicep` references that existing app and identity and no longer declares a new App Service or SQL firewall rule. Its resource-group parameter is limited to `rg-common-understanding-dev-bb19`; do not run `azd provision` with the `common-understanding-live` environment. The separate `infra/consolidation.bicep` is the reviewed scope for workload/purpose tags, B1-to-B3, Search reader, VNet integration/peering, and APIM/Front Door origin updates.

Native .NET packaging and focused related-arguments tests pass, and the AZD deploy preview resolves the populated app without any Azure tag update. The direct consolidation What-If contains five creates and five updates, with no deletions. The broad milestone `azd provision --preview` reports unrelated template drift; do not apply it without review. No Azure changes should be made until validation and explicit live-deployment approval are complete.

The milestone reference-framework index is empty because no reference documents were imported; Blob payload import/export and Foundry inference were not exercised. A separate `public-social-arguments` index now contains 95 public, non-shadow-banned production arguments and 256-dimensional local vectors. The backfill reads the production app's public feed, omits authors, makes no production DB writes, and uses no paid embedding inference. A vector smoke test returned a result; the temporary index-scoped Search Data Contributor role was removed and verified absent. Direct production SQL access was blocked by changing client egress; its temporary `/32` was removed and verified absent. The Search import therefore required no SQL firewall change. The on-demand report still has no per-workload Cost Management rows for 2026-12-17/18; the 60-day spend streak remains unverified. Local floor-worker retry changes have not been redeployed.

## Related public arguments

On 2026-12-21 the feature went live on the populated `common-understanding-v2` app, with index-scoped Search Index Data Reader and no SQL changes. The Live Map still returned 1,084 nodes, sampled node pages showed five related contributions each, and a sampled link returned HTTP 200. See the [current workload summary](workload-summary.md) for live services and remaining approval gates.

The feature activates when a Search endpoint is configured unless `PublicArgumentSearch:Enabled=false` is explicitly set. The live app uses `PublicArgumentSearch:Endpoint` and index-scoped read access to `public-social-arguments`. After Search returns candidate IDs, a bounded HTTPS lookup rechecks the latest 100 public contributions. `PublicArgumentSearch:PublicFeedUrl` can override the default feed. The feature does not write to Search or require paid model inference.

Open a proposition on the Live Map and follow its linked contribution or open the full graph node page. **Related public arguments** lists up to five other contributions on a linked detail page (excluding the one already open). Ranking is based on similar wording, not agreement; displayed text and visibility are rechecked against the current public feed, never read from stale Search text. An unavailable message indicates a Search/feed request failure; an empty result can mean none of the snapshot candidates remain in the latest 100 feed items.

The current index is a one-time snapshot from the production feed, not a continuous sync. A candidate is shown only if it still appears in the current public feed; newly added posts cannot match until the index is refreshed. The feature reads only public feed data and does not access production SQL. Feed/Search failures produce an unavailable message rather than displaying stale index text. The milestone deployment currently has no graph nodes or public feed items, so the UI cannot show matches there until that app has graph data; this deployment did not copy production records into milestone SQL.

## Approved cost estimate

| Workload | SKU | Daily estimate (USD) | Monthly estimate (USD) |
|---|---|---:|---:|
| App Service | Linux Basic B3 | $1.680 | $51.10 |
| Azure SQL Database | Standard S2, 50 DTU | $2.420 | $72.60 |
| Azure AI Search | Central US Basic, 1 replica x 1 partition | $2.400 | $73.00 |
| Schwartz classifier VM | Standard_D2ps_v7 + 32 GiB Standard SSD LRS | $2.398 | $72.93 |
| Container Registry | Premium | $1.667 | $50.00 |
| Azure Front Door | Standard + one WAF policy + one custom rule | $1.367 | $41.00 |
| API Management | Developer, 1 unit | $1.680 | $51.10 |
| App Configuration | Standard | $1.200 | $36.00 |
| **Fixed estimate for eight counted workloads** |  |  | **$447.73** |

Blob Storage is estimated at $0.21/month for 10 GiB and is not counted. Foundry tokens, telemetry ingestion, cross-region SQL/Search traffic, Front Door requests/egress, registry overages, Blob transactions, taxes, and currency movement are excluded. The approved split-region fixed estimate is $447.94/month, leaving $2.06 under the $450 USD cap before variable charges. East US 2 B3 and APIM Developer are $0.070/hour; Central US SQL S2 is $2.42/database-day and Search Basic is $0.100/hour. The resource-group budget is CAD 644, based on the refreshed CAD/USD ratio of 1.431493 and the $450 cap; refresh billing currency and FX immediately before deployment. Budget alerts at 80% and 100% notify but do not stop spending. Existing production-resource costs in `CommonUnderstanding` are outside this disposable resource group's estimate and budget.

## Security and deployment prerequisites

- The active group contains East US 2 workloads plus Central US SQL S2 and AI Search Basic. The SQL grant and EF migration completed only in the new database; the exact-IP temporary SQL firewall rule was removed and verified. The App Service image is deployed; Front Door and APIM routes return HTTP 200. The classifier is running and healthy on the private VM.
- Set `$env:AZURE_EXTENSION_DIR = Join-Path $env:TEMP 'cu-az-empty-extensions'` before Azure CLI commands to avoid the known user-profile Application Insights extension permission error.
- Apply `workload=<name>` and `purpose=startup-credit-milestone` to every taggable resource. The resource group also uses `azd-env-name`; the App Service site uses `azd-service-name=web`. Budget, role assignments, the implicit VM OS disk, and nested children such as Front Door routes and blob containers do not support independent tags; associate them with their tagged parent.
- Before deployment, validate provider registration, East US 2 and Central US capacity, current Retail prices, and Foundry model quota. The Front Door and APIM tiers have no production SLA; the design intentionally has one instance and no zone redundancy.
- Use the signed-in Entra user's object ID/name/email, a VM SSH public key, the approved budget contact `commonunderstanding@outlook.com`, a refreshed billing-currency FX ratio, and the deployment machine's public IPv4 for the temporary SQL grant firewall rule. These are AZD environment values, not committed parameter values. AZD authentication is separate from Azure CLI authentication; run `azd auth login` before previewing or deploying.
- The exact SQL firewall input is the public NAT egress IPv4 seen by Azure. Obtain it from the network administrator or router status; do not use a broad firewall rule or send the IP in chat. If it is not known, do not provision: the post-provision SQL grant hook will refuse to run without it.
- The SQL server uses Entra-only authentication. The post-provision hook requires the .NET 9 SDK (prefers `$HOME\.dotnet\dotnet.exe`), runs the server/database-guarded `infra/sql/grant-app-service-user.sql`, and applies EF migrations only to the new dedicated database. A single public-IPv4 firewall rule is created for the deployment machine and removed/verified in a `finally` path. Production SQL is never targeted.
- App Service allows Azure Front Door and the APIM service tag while retaining default deny. In this deployment, APIM public IP `20.36.243.188` is not covered by the `ApiManagement` tag, so `APIM_PUBLIC_IP_ADDRESS` adds that APIM address as a `/32` allow rule. If APIM is recreated, refresh the value from `az apim show --query publicIpAddresses[0]` and reprovision; do not broaden the rule.
- Seed `foundry-api-key` into Key Vault after the vault and deployer role assignment exist. Never put the key in Bicep, parameters JSON, scripts, shell history, or logs.
- AZD locally builds the web image for Linux AMD64 and pushes it to ACR. The ACR Tasks remote-build option is disabled to avoid build-task usage. The postdeploy hook builds/pushes the classifier image for Linux ARM64, then uses VM Run Command to install it.
- `infra/main.parameters.json` binds `webContainerImage` to AZD's `${SERVICE_WEB_IMAGE_NAME}`. Run `azd package --all --no-prompt` before `azd provision` so the current image reference is available; later provisions then preserve the deployed tag instead of reverting the App Service to a placeholder. The initial app image is published by `azd deploy`.
- The classifier VM has no public IP. The NSG permits TCP 8080 only from the App Service integration subnet. The VM uses its managed identity to pull from ACR.
- The classifier uses `Standard_D2ps_v7` (Arm64); its Ubuntu 24.04 Gen2 image supports NVMe, and the Bicep NIC enables required accelerated networking.
- App Configuration disables local/key authentication and uses ARM `Pass-through` authentication for deploying its key-values. The first `azd provision` creates the store and a store-scoped temporary `App Configuration Data Owner` role for the deployer, with key-value creation disabled. After the role propagates, set `APP_CONFIGURATION_VALUES_ENABLED=true` and provision again. Then run `infra/scripts/Remove-TemporaryDeploymentRoles.ps1` to remove the store-scoped Data Owner role and the registry-scoped `AcrPush` role after both images are published; verify both are absent. The application remains disabled during initial provisioning; after its Data Reader role propagates, set `APP_CONFIGURATION_ENABLED=true` and reprovision.
- The deployer receives `AcrPush` on the new registry only while images are published. After the images are pushed, set `DEPLOYER_ACR_PUSH_ENABLED=false` and reprovision to remove that role.
- Cost Management reports CAD for this subscription. The floor checker should compare local billing-currency spend with $1.05 USD using a refreshed FX value; missing tag groups are treated as zero, not silently omitted.

## AZD deployment

> **Historical milestone runbook:** The commands below describe the already-deployed isolated milestone stack. They are not approval to provision it again or to target `CommonUnderstanding`. The live AZD environment is for code deployment only; its deployment preview remains blocked until the existing app is tagged and the consolidation is approved.

The user approved East US 2 with SQL and Search in Central US and the updated fixed estimate. The App Configuration template uses ARM pass-through authentication with local auth disabled and staged key creation. Infrastructure provisioning, application configuration, and `azd deploy` are complete; the classifier postdeploy result-parser fix is validated. The temporary ACR Push and App Configuration Data Owner roles were cleaned up and verified absent.

Select the approved local AZD environment. Use the signed-in Entra user for SQL administration and the temporary store-scoped App Configuration role, and verify the deployment machine's public IPv4 and current billing FX before the preview. The existing SSH public key is read from the user's profile.

```powershell
$env:AZURE_EXTENSION_DIR = Join-Path $env:TEMP 'cu-az-empty-extensions'
$env:Path = [System.Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [System.Environment]::GetEnvironmentVariable('Path', 'User')
$azdPath = (Get-Command azd -CommandType Application).Source
function Invoke-Azd {
    param([Parameter(ValueFromRemainingArguments = $true)][string[]]$AzdArguments)
    $previousUserAgent = $env:AZURE_DEV_USER_AGENT
    try {
        $env:AZURE_DEV_USER_AGENT = 'microsoft_foundry_skill'
        & $azdPath @AzdArguments
        if ($LASTEXITCODE -ne 0) { throw "azd command failed: $($AzdArguments -join ' ')" }
    }
    finally {
        if ($null -eq $previousUserAgent) { Remove-Item Env:AZURE_DEV_USER_AGENT -ErrorAction SilentlyContinue }
        else { $env:AZURE_DEV_USER_AGENT = $previousUserAgent }
    }
}
$user = az ad signed-in-user show --output json | ConvertFrom-Json
$tenant = az account show --subscription '3425f381-90e9-49d2-8a85-4c3cab0599ab' --query tenantId --output tsv
$sshPublicKey = (Get-Content -Raw "$HOME\.ssh\id_ed25519.pub").Trim()
$budgetContactEmail = 'commonunderstanding@outlook.com'
$migrationClientIp = Read-Host 'Verified deployment-machine public NAT IPv4 (from your network administrator/router)'
$billingCurrencyPerUsd = Read-Host 'Current billing-currency units per USD'
if ([string]::IsNullOrWhiteSpace($migrationClientIp)) { throw 'Do not provision until the exact public IPv4 is known.' }

if (Test-Path -LiteralPath '.azure\common-understanding-dev-bb19\.env') {
    Invoke-Azd env select common-understanding-dev-bb19
} else {
    Invoke-Azd env new common-understanding-dev-bb19 --no-prompt
}
Invoke-Azd auth login --tenant-id $tenant
Invoke-Azd env set AZURE_SUBSCRIPTION_ID '3425f381-90e9-49d2-8a85-4c3cab0599ab' | Out-Null
Invoke-Azd env set AZURE_LOCATION 'eastus2' | Out-Null
Invoke-Azd env set AZURE_SQL_LOCATION 'centralus' | Out-Null
Invoke-Azd env set AZURE_SEARCH_LOCATION 'centralus' | Out-Null
Invoke-Azd env set AZURE_ENV_NAME 'common-understanding-dev-bb19' | Out-Null
Invoke-Azd env set AZURE_RESOURCE_GROUP 'rg-common-understanding-dev-bb19' | Out-Null
Invoke-Azd env set AZURE_TENANT_ID $tenant | Out-Null
Invoke-Azd env set AZURE_PRINCIPAL_ID $user.id | Out-Null
Invoke-Azd env set AZURE_PRINCIPAL_NAME $user.displayName | Out-Null
Invoke-Azd env set AZURE_PRINCIPAL_EMAIL $user.userPrincipalName | Out-Null
Invoke-Azd env set BUDGET_CONTACT_EMAIL $budgetContactEmail | Out-Null
Invoke-Azd env set VM_ADMIN_PUBLIC_KEY $sshPublicKey | Out-Null
Invoke-Azd env set SQL_MIGRATION_CLIENT_IP $migrationClientIp | Out-Null
Invoke-Azd env set APIM_PUBLIC_IP_ADDRESS '' | Out-Null
Invoke-Azd env set USD_TO_BILLING_CURRENCY $billingCurrencyPerUsd | Out-Null
Invoke-Azd env set APP_CONFIGURATION_ENABLED 'false' | Out-Null
Invoke-Azd env set APP_CONFIGURATION_VALUES_ENABLED 'false' | Out-Null
Invoke-Azd env set DEPLOYER_APPCONFIG_DATA_OWNER_ENABLED 'true' | Out-Null
Invoke-Azd env set DEPLOYER_ACR_PUSH_ENABLED 'true' | Out-Null
```

The AZD environment values live under ignored `.azure/<environment>` state; do not store the Foundry API key there. `azd auth login` opens Microsoft's interactive sign-in flow. Set `AZURE_LOCATION=eastus2`, `USD_TO_BILLING_CURRENCY=1.431493` (refresh before deployment), `APP_CONFIGURATION_ENABLED=false`, `APP_CONFIGURATION_VALUES_ENABLED=false`, `DEPLOYER_APPCONFIG_DATA_OWNER_ENABLED=true`, `DEPLOYER_ACR_PUSH_ENABLED=true`, and initially leave `APIM_PUBLIC_IP_ADDRESS` empty. After `azure-validate` passes, run `azd package --all --no-prompt` to populate `SERVICE_WEB_IMAGE_NAME`, then run `azd provision --preview` and review it. Run `azd provision --no-prompt` (not `azd up`) to create resources with App Configuration values omitted. The first post-provision hook grants SQL access, runs migrations only against the new database, and removes the exact-IP firewall rule in its `finally` path. Read APIM's public IP using `az apim show --subscription <subscription> -g <resource-group> -n <apim-name> --query publicIpAddresses[0] -o tsv`, set `APIM_PUBLIC_IP_ADDRESS`, wait for the store-scoped App Configuration Data Owner role to propagate, set `APP_CONFIGURATION_VALUES_ENABLED=true`, and run `azd provision --no-prompt` again; this creates the approved key-values and exact APIM `/32` allow rule. Then seed the Foundry key in Key Vault, set `APP_CONFIGURATION_ENABLED=true`, reprovision, and run `azd deploy --no-prompt`; the postdeploy hook builds/pushes the Linux ARM64 classifier and installs it on the private VM through VM Run Command. After both images are published and settings are seeded, run `infra/scripts/Remove-TemporaryDeploymentRoles.ps1`; it removes and verifies only this deployer's ACR Push and App Configuration Data Owner assignments at the two approved resource scopes. Then set `DEPLOYER_ACR_PUSH_ENABLED=false` and `DEPLOYER_APPCONFIG_DATA_OWNER_ENABLED=false` in local AZD state. Do not paste the SQL client IP or Foundry secret into chat.

After the Key Vault role has propagated, seed `foundry-api-key` using a secure prompt (never paste it into chat, source, or logs). After `APP_CONFIGURATION_ENABLED=true` is provisioned and both images are published, run the guarded temporary-role cleanup script. Set the temporary-role flags to `false` locally so future deployments do not recreate the assignments.

## Application wiring

- App Service serves the .NET MVC/Razor application. API requests pass through Front Door and APIM according to the existing route configuration.
- Azure App Configuration supplies the existing `FeatureManagement` settings. It is disabled in the first deployment until the managed-identity data-reader assignment has propagated; enable it with `enableAppConfiguration=true` afterward.
- `ReferenceFrameworkFitService` maintains the 256-dimensional proposition index in Azure AI Search and uses vector candidates for its strongest-match list. Existing local cosine scoring and relationship persistence remain authoritative.
- Reference document imports and private project JSON exports are archived to private, versioned Blob containers.
- `WorldviewService` uses the private Schwartz classifier endpoint to compute value vectors. Classifier failures are explicit and leave chain changes uncommitted.
- Azure Monitor OpenTelemetry exports normal application telemetry using `APPLICATIONINSIGHTS_CONNECTION_STRING`. Argument decomposition logs structured analysis-run ID, configured primary model, prompt version, elapsed time, and result counts without logging prompt text.
- The Foundry deployment uses `gpt-4.1-mini` version `2025-04-14`, Global Standard capacity 1; token billing is variable and no evaluation job is scheduled.
- The App Service hosted worker queries the resource group's prior-UTC-day Cost Management data once daily and writes a structured per-workload floor result to application logs. It converts from the configured billing currency using the approved exchange-rate parameter; missing workload rows are reported as zero.

The integrations have been compiled and locally tested. The live milestone app returns HTTP 200 from Front Door `/health`; the private classifier returns Healthy from the VM. No model evaluation was run. Never point a migration at the existing production database.

## Public-argument Search backfill

`infra\scripts\Import-PublicArgumentsToSearch.ps1` is a one-time backfill from the production app's public feed (maximum 100 items). The route only serves public, non-shadow-banned arguments. The script omits author IDs and stores the public text/tags plus 256-dimensional `local-char-ngram-v1` vectors, matching the app's existing deterministic `LocalEmbeddingGenerator`; it does not call a paid model or access SQL directly. The current run indexed 95 unique items and passed a vector-search smoke test. The feed output doesn't expose whether more than 100 items exist, so the script stops rather than claiming completeness if it reaches the cap. No ongoing index sync is configured; new/updated arguments need a future sync path.

Production SQL `CommonUnderstanding` is paid serverless (`useFreeLimit=false`), GP_S_Gen5_2 with 0.5–2 vCores and a 60-minute auto-pause. Central US retail compute is $0.62611/vCore-hour; the $2/day target is not a cap. Microsoft for Startups credits cover eligible Azure consumption when this is the sponsored subscription and credits remain, but the balance was not verified. The production database is outside the CAD 644 milestone resource-group budget.

## Cost report

The on-demand report queries both application and milestone resource groups by default. It counts the populated app plan and its current SQL database, not the deleted duplicate plan or unused S2 database. To inspect the legacy milestone group separately, pass `-ResourceGroupName rg-common-understanding-dev-bb19`. Missing billing rows do not establish a qualifying day. The hosted worker uses the same two-group attribution, with Cost Management Reader in both groups. It runs at 00:00 UTC on the always-on app and writes results to App Service logs. The first run was verified for December 20 UTC.

`infra\scripts\Get-WorkloadCostReport.ps1` queries the last 60 complete UTC days from Cost Management, prints daily spend for each counted workload, and reports each current consecutive-days-above-$1 streak. It acquires an ARM token from the signed-in Azure CLI and posts JSON with `Invoke-RestMethod`; the PowerShell `az rest --body` path returned an invalid-dataset error for this payload. It retries transient 429/503 responses and needs Cost Management Reader access. Its default CAD/USD rate is the approved 1.431493; pass `-BillingCurrencyPerUsd` to refresh it. The hosted daily check uses the same scope and `CostManagement:DailyFloorCheck` app settings. The first live two-day report returned no per-workload rows for 2026-12-17/18, so no floor or streak is confirmed yet; billing data may lag.

## Teardown

Do not delete the milestone resource group as an isolated teardown: the populated app now depends on its public edge, Search, and private classifier network. First remove or replace those dependencies and verify the populated app through its new route. Never delete `CommonUnderstanding` as part of milestone teardown. Key Vault purge protection can keep the name reserved after a future authorized teardown.
