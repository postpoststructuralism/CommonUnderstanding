---
name: repair-production-app-service
description: Diagnose and repair a live Common Understanding App Service failure using production evidence, focused validation, clean deployment, and post-restart proof.
triggers:
  - "production is broken"
  - "endpoint returns 500"
  - "recommended feed is down"
  - "App Service incident"
  - "production regression"
edges:
  - target: patterns/deploy-azure.md
    condition: when the diagnosis is complete and a package must be deployed
  - target: patterns/change-database-schema.md
    condition: only when production evidence proves schema drift or a migration is required
  - target: patterns/debug-background-processing.md
    condition: when the failing path is owned by a queue or hosted worker
grounds_to:
  - CommonUnderstanding/Program.cs
  - CommonUnderstanding/CommonUnderstanding.csproj
last_updated: 2026-12-23
---

## First Request After SQL Auto-Pause

On 2026-12-23 at 03:30:15 and 03:30:35 UTC, unhandled SQL `40613` (database unavailable) reached `CookieAuthenticationHandler.HandleAuthenticateAsync` before the page action. SQL auto-pause is 60 minutes and App Service Always On was already enabled. After resume, the homepage and `/health` returned 200. A warm anonymous probe does not exercise this failure: replay the landing navigation with a valid auth cookie after SQL auto-pauses.

The fix scopes retry to public Conversation and Live Map GET/HEAD actions, waiting 2, 4, and 8 seconds before retrying the account existence check. After exhaustion, the page renders as a guest for that request without clearing or renewing the unverified cookie. Protected and mutation endpoints retain existing validation. The Live Map shell no longer queries unused graph counts. Code-only release `69107895-5a60-450c-b18d-92857277a7ed` is active. Both landing pages returned 200 during the SQL pause/resume window. SQL-backed feed/detail requests initially failed and recovered after resume; the warm live graph had 1,084 nodes. No cloud settings, migration, or routing changes were made. Signed-in pause handling was covered by tests, not a signed-in production replay.

# Repair a Production App Service Failure

## Fixed Target

```powershell
$subscription = '3425f381-90e9-49d2-8a85-4c3cab0599ab'
$resourceGroup = 'CommonUnderstanding'
$app = 'common-understanding-v2'
$baseUrl = 'https://common-understanding-v2.azurewebsites.net'
$project = '.\CommonUnderstanding\CommonUnderstanding.csproj'
$publish = '.\CommonUnderstanding\bin\Release\net9.0\publish'
```

Production uses Linux App Service, .NET 9, SQL Server, and database `CommonUnderstanding`. Production startup skips automatic EF migrations and seed initialization; apply schema or seed changes explicitly before deploying code that depends on them.

## Confirmed Incident: Missing Production Database (2026-12-17)

Read-only Kudu runtime logs show SQL error 4060: `Cannot open database "CommonUnderstanding" requested by the login`. The homepage exception originates in `UnderstandingQueryService.GetQuickStatsAsync`, called by `HomeController.Index`; feed requests also fail on database access. The App Service `DefaultConnection` still targets `cu-sql-zhpcjg.database.windows.net` / `CommonUnderstanding`.

Azure Activity Log records successful deletion of `CommonUnderstanding` on **2026-11-22 at 04:09:17.2178547 UTC**, correlation ID `b9f98063-1c7b-4b84-9c73-7399a47663dc`. A separate restored copy, `CommonUnderstanding-restore-20260922-0350`, was also deleted shortly afterward. The application database GET now returns `404 ResourceNotFound`; the server database list contains only `master`. The first retained homepage HTTP 500 is November 27, not proof of the exact first failed request after deletion.

As of December 17, both the server's `restorableDroppedDatabases` list and the eastus long-term backup list for this database are empty. Recovery requires locating another backup/export or engaging Azure support; do not create an empty replacement and describe it as data recovery. No production settings, databases, deployments, or restarts were changed during this diagnosis.

### Authorized Empty Free-Offer Restoration (2026-12-17)

The user authorized recreating the database under the free offer and running existing seeds. The first creation failed with `ProvisioningDisabled`: only the default idle auto-pause delay is allowed when free-limit exhaustion behavior is AutoPause. Removing the explicit 15-minute delay preserved all cost safeguards. The corrected request passed ARM validation and what-if at 03:58 UTC; only the missing database was an active Create change. The corrected creation was accepted at 03:59:04 UTC, reached terminal Succeeded, and the database reports creation at 03:59:52 UTC. Do not treat HTTP 202 or transient resource GET404 as a completed operation; monitor the asynchronous operation and terminal errors before retrying.

Verified persisted settings: GP_S_Gen5 serverless, maximum 2 vCores / minimum 0.5, 32 GB data maximum, local backup redundancy, `useFreeLimit=true`, `freeLimitExhaustionBehavior=AutoPause`, default `autoPauseDelay=60`, status Online. Never enable paid overages to bypass a free-offer provisioning restriction. Existing Basic B1 hosting remains unchanged and separately billed.

Applied the reviewed SQL generated from all ten existing migrations using the deployed app connection held in memory and encrypted SQL transport. A unique temporary single-IP firewall rule was created and removed in `finally`; a subsequent GET404 confirmed removal. Migration history contains ten rows, the database has 84 tables, and SocialArguments/UserAccounts both contain zero rows. Live homepage, `/api/feed?offset=0&limit=5`, `/api/feed/recommended?offset=0&limit=5`, and `/Account/Login` all returned HTTP 200; feeds returned empty item arrays. No application redeployment, restart, credential change, or Development-mode change was needed.

This restores an empty working schema, not deleted user data. Production seed execution is blocked: the root baseline SQL contains truncated/malformed strings, while Phase2SeedData creates a fixed-password demo account and fabricated activity/validation scores. Neither seed was executed. The initial seed-file search found no safe standalone alternative. Follow-up read-only inspection found a surviving `(localdb)\MSSQLLocalDB` database `CommonUnderstanding`: 84 tables, ten migrations, approximately 132,308 total rows, including 121 Arguments, 105 SocialArguments, 110 SocialPropositions, 324 UnderstandingNodes, and five UserAccounts. Existing project records document a September 23 production refresh from the complete development database (76 tables / 106,538 rows), so standalone seed scripts were not the only historical population path. The original committed baseline SQL is already malformed; this is not a new free-tier limitation. The surviving local database is a candidate restoration source, not yet a vetted production export or proof of recovery of later production-only records. Review content/account suitability and schema compatibility before any transfer; do not copy unrelated local databases or run nonproduction startup against production.

### Replay Assessment (2026-12-17)

Following the user's explicit instruction to populate production through normal iterative submission, exported and replayed 99 Complete analytical arguments owned by `common-understanding-ai` from the surviving LocalDB. Excluded 16 Draft arguments and six Complete arguments from other/unresolved accounts. Registered the labelled `historical-ai-replay` account through the normal registration form with a strong generated password retained only in session-local credentials. This is regeneration from surviving historical inputs, not recovery of deleted production-only data.

Final replay verification: 99 selected source records, 99 unique production argument IDs, 99 completed analyses, and 99 normal review confirmations. Source-to-production ledgers retain raw-text SHA-256 hashes and prevent duplicate submissions. A separate fresh authenticated pass retrieved all 99 persisted `/Argument/WhatChanged/{id}` pages with HTTP 200 and the central claim/map-contribution content. The public `/CommonUnderstanding` page returned HTTP 200 and reported 1,084 propositions; sampled public node pages also returned HTTP 200. Homepage returned HTTP 200. SQL free-offer protections remained enabled with exhaustion AutoPause; no paid-overage setting, deployment, or direct data insertion was used. Hosted inference costs remain unmeasured.

Use the actual deployed protocol, not current local controller assumptions: Submit redirects to Analyze, whose HTML supplies a GET EventSource stream URL (an attempted POST returned 405 before analysis started). Require the SSE complete event and a persisted owner-scoped Review page. Preserve extracted claim/premise fields and antiforgery when confirming Review with `Action=publish`. The deployed confirmation redirects to `/Argument/WhatChanged/{id}`, unlike local source's `/Argument/View/{id}`. Argument 1 was confirmed once and verified before continuation; do not blindly repeat a POST after an unexpected redirect. This deployed Review workflow populates the older understanding map, not SocialArguments: the Feed was still empty after all confirmations. Follow-up repair used each existing `/Argument/View/{id}` form's authenticated, antiforgery-protected POST `/Argument/Publish/{id}` to publish all 99 analyses without resubmitting or reanalyzing. Exact source-text matching verified one public Feed post per selected source argument; a final `/api/feed?sort=recent&limit=100` check returned 99 items and 99 unique social IDs. Fresh headless Edge rendered 21 cards on the initial Feed page. Keep the session publication ledger for duplicate safety; a publish button remaining on the View page does not mean publication failed.

The interactive `/UnderstandingGraph` uses a separate graph and versioned static skeleton. Triggered its rebuild exactly once at 06:58:49 UTC on December 17. The HTTP client disconnected, but production logs show the server continued: five schemas created, zero syntheses, snapshot ID 1 captured, and `skeleton-v1797491014.json` successfully generated at 07:03:35 UTC with 150 nodes and 500 edges. The previously empty manifest was observed while the rebuild was still in progress; no repeated rebuild was needed. Both the default public manifest and its static URL now return the populated skeleton. Fresh headless Edge rendered 150 network nodes and 500 edges, a real canvas, and no page JavaScript errors. A final dynamic map response returned 1,084 nodes and 5,000 edges; these are response counts, not an unrestricted database inventory. Browser screenshots and JSON evidence are retained only in session artifacts. Do not assume a client disconnect cancels server work: inspect completion logs and manifest/files before repeating expensive analysis. No new deployment, direct SQL insert, restart, or paid-tier change was required for this visibility repair.

A follow-up read-only query of the surviving LocalDB's `dbo.__EFMigrationsHistory` succeeded and returned all ten expected migration IDs, ending with `20261118050007_AddConversationPersistenceAndJournal`, all at EF product version `9.0.3`. This matches the repository migration sequence, but does not establish provenance or permission for the records. Azure resource metadata currently reports the production database Online on `GP_S_Gen5` with a 32 GB maximum and the App Service Running; these status checks do not establish replay cost limits or authenticated application access. No production SQL contents, application settings, or model calls were accessed in this follow-up.

The live, unauthenticated `/api/aistatus/status` response reports `DeepSeek-V4-Flash` as primary, `DeepSeek-V4-Pro` as secondary/Pro, and Ollama enabled. This identifies configured providers, not their billing terms or current spend. A normal analysis can issue two concurrent decomposition prompts, an informal-fallacy prompt, and an adjudication narrative prompt; claim extraction may add another hosted request when heuristics cannot select a claim. Provider fallback may attempt additional backends. The source's AI access-policy counter is in-memory-per-database-account tracking, but no call sites to `EnforceAndTrackAsync` were found in this workflow, and the recreated production database's local-source counters were empty; do not rely on the configured 120-request limit to cap replay.

`POST /Argument/Submit` is authenticated and antiforgery-protected, while analysis is owner-scoped and only runs for drafts. An unauthenticated GET redirects to login. There is no approved bulk-replay route. Before any replay, verify provider billing/rates and authenticated policy behavior, compare source and production migration histories, establish the provenance/consent of each selected record, and use only a deliberately small, approved test set with explicit spend and request caps. Do not force-reanalyze complete records or bypass authentication/antiforgery. No credentials, prompt text, argument bodies, or live settings containing secrets were retrieved.

### December Billing Attribution (2026-12-17)

Subscription Cost Management `ActualCost`, December 1 through December 17 at 03:23 UTC, grouped by resource and meter, returned CAD 9.2718255 for `common-understanding-v2-plan` / `B1` and CAD 0.000558285 for a storage account's Hot LRS Write Operations. No SQL charge rows were returned. These are accrued pre-tax costs, not a final invoice. Current ARM metadata confirms the Linux App Service plan is Basic B1 with one instance and one attached site; the production app is attached to that plan. SQL deletion or lack of app traffic does not remove dedicated hosting charges. A daily-cost follow-up was throttled (HTTP 429); no daily rate or monthly forecast was established. No billing configuration or resource tier was changed.

### CLI Profile / Cached Account Mismatch

`az account show` can succeed from profile metadata while authenticated commands fail because the profile's account is absent from the MSAL cache. This is distinct from the damaged CLI extension directory. Do not clear shared caches or sign out other users. An existing cached account matching the signed-in VS Code identity can authenticate silently through the Windows broker. The diagnostic session used the installed CLI runtime's `Identity` with encrypted cache and Windows broker enabled, kept the ARM token only in memory, and downloaded `/api/zip/LogFiles/` from the app's SCM host using bearer authentication. No publishing credentials or tokens were printed or persisted. This internal CLI API is version-dependent.

## Fast Path

Follow this order. Do not inspect migrations, broad code surfaces, or deployment scripts before obtaining the production exception.

1. Reproduce the failing route and one nearby control route.
2. Download current logs and extract the exact exception and owning source line.
3. Read only that owning method and its nearest focused test.
4. State one cause and one check that can disprove it.
5. Make the smallest repair, then immediately run the focused test.
6. Build. Check migration state when the release depends on schema changes; production startup will not apply them.
7. Clean, publish, inspect, package, and deploy once.
8. Prove recovery with route responses and a post-restart log window.

Stop as soon as a step identifies the controlling fault. Do not continue exploring competing theories unless the next check disproves the current one.

## 1. Establish the Failure Boundary

Use non-interactive HTTP requests. On Windows PowerShell 5.1, include `-UseBasicParsing` to avoid the HTML parsing prompt.

```powershell
$routes = @('/', '/api/feed?offset=0&limit=5', '/api/feed/recommended?offset=0&limit=5')
foreach ($route in $routes) {
    try {
        $response = Invoke-WebRequest -UseBasicParsing -Uri ($baseUrl + $route) -TimeoutSec 180
        [pscustomobject]@{ Route = $route; Status = [int]$response.StatusCode; Bytes = $response.RawContentLength }
    } catch {
        [pscustomobject]@{ Route = $route; Status = [int]$_.Exception.Response.StatusCode; Error = $_.Exception.Message }
    }
}
```

A working control route plus one failing route localizes the incident. Do not infer schema drift from a generic 500 page.

## 2. Read the Real Exception First

The configured Azure CLI extension directory is damaged on this workstation. Set an empty temporary extension directory before every `az` operation.

```powershell
$extensionDir = Join-Path $env:TEMP 'az-empty-extensions'
New-Item -ItemType Directory -Path $extensionDir -Force | Out-Null
$env:AZURE_EXTENSION_DIR = $extensionDir
az account set --subscription $subscription

$logZip = Join-Path $env:TEMP "$app-logs.zip"
Remove-Item $logZip -Force -ErrorAction SilentlyContinue
az webapp log download --name $app --resource-group $resourceGroup --log-file $logZip
```

Kudu archives can contain colon-bearing filenames that Windows cannot extract. Do not use `Expand-Archive`. List and stream entries directly:

```powershell
$entries = @(tar.exe -tf $logZip)
$entries | Where-Object { $_ -match 'default_docker\.log$|containerStream\.log$' } | Select-Object -Last 20

$entry = $entries | Where-Object { $_ -match 'default_docker\.log$' } | Select-Object -Last 1
$lines = @(tar.exe -xOf $logZip $entry)
$lines | Select-String -Pattern 'Unhandled exception|ReadOnlySpan|SqlException|Invalid column|fail:' -CaseSensitive:$false | Select-Object -Last 80
```

Use the exception’s first application frame as the code anchor. If it names an EF query, inspect that expression before examining migrations.

## 3. Known .NET 9 / EF Failure

Symptom:

```text
ReadOnlySpan<Guid>
```

Cause: a captured `Guid[]` used by `Contains` inside an EF expression can bind through a .NET 9 span path that EF's parameter funcletizer cannot interpret. The failure occurs before SQL is sent.

Repair all equivalent EF-bound ID collections in the owning method:

```csharp
var ids = source.Select(item => item.Id).ToList();
query = query.Where(row => ids.Contains(row.Id));
```

Do not change unrelated arrays. A successful SQL Server execution emits `OPENJSON(@__...Ids...)`, which is useful post-deployment proof.

## 3a. Known Partial ZIP Deployment Failure

Symptoms:

```text
rsync: ... failed to stat "/home/site/wwwroot/...\\...": Invalid argument (22)
System.BadImageFormatException: Index not found. (0x80131124)
Segmentation fault (core dumped) dotnet CommonUnderstanding.dll
```

Cause: a ZIP created with Windows backslash entry names can partially synchronize on Linux App Service. The resulting mixed assembly set may still serve some routes while throwing metadata errors or crashing on others. The logging pipeline can mask the original request exception when formatting its corrupted stack trace.

Repair: do not patch the affected route. Create a fresh Release publish, package it with `tar.exe -a`, reject any archive entry containing `\\`, and deploy once with `--clean true --restart true`. If the CLI times out waiting for startup, do not redeploy immediately; check the live routes and the server-side startup log because the application may have started after the deployment poller timed out.

## 4. Focused Validation

Run the narrow test immediately after the first edit:

```text
CommonUnderstanding.Tests/Services/FeedRankingServiceTests.cs
```

Then run the workspace `build` task. Do not deploy when the focused tests or build fail. Existing tests may cover ranking math without executing EF translation; production logs and post-deployment SQL markers remain required evidence for this incident class.

## 5. Check Migration Compatibility

Skip this section when the release has no schema dependency. Otherwise, compare repository migrations to production and apply reviewed migrations explicitly before deployment; production startup does not call `MigrateAsync()`.

Create a temporary single-IP SQL firewall rule, query with EF, and remove the rule in `finally`. Never print the connection string.

```powershell
$sqlServer = 'cu-sql-zhpcjg'
$ruleName = 'copilot-migration-audit'
$publicIp = (Invoke-RestMethod -Uri 'https://api.ipify.org').Trim()
try {
    az sql server firewall-rule create --resource-group $resourceGroup --server $sqlServer `
        --name $ruleName --start-ip-address $publicIp --end-ip-address $publicIp --output none

    $settings = az webapp config appsettings list --name $app --resource-group $resourceGroup | ConvertFrom-Json
    $env:ConnectionStrings__DefaultConnection = ($settings | Where-Object name -eq 'ConnectionStrings__DefaultConnection' | Select-Object -First 1).value
    $env:DatabaseProvider = 'SqlServer'
    dotnet ef migrations list --project $project --startup-project $project --no-build `
        --configuration Debug --connection $env:ConnectionStrings__DefaultConnection
    if ($LASTEXITCODE -ne 0) { throw 'Migration history query failed.' }
} finally {
    Remove-Item Env:ConnectionStrings__DefaultConnection -ErrorAction SilentlyContinue
    az sql server firewall-rule delete --resource-group $resourceGroup --server $sqlServer `
      --name $ruleName --output none 2>$null
}
```

Verify deletion with `az sql server firewall-rule list`. If any migration is marked `(Pending)`, stop: review it under `change-database-schema.md` before restarting production. If none are pending, continue.

## 6. Build a Clean Package

`dotnet publish` does not clean stale output. Delete only the generated publish directory first.

```powershell
Remove-Item $publish -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish $project -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Release publish failed.' }

$forbidden = @(Get-ChildItem $publish -Directory -Recurse | Where-Object { $_.Name -in @('artifacts', '.git', 'publish') })
if ($forbidden.Count -ne 0) { throw "Forbidden publish directories: $($forbidden.FullName -join ', ')" }
if (-not (Test-Path (Join-Path $publish 'CommonUnderstanding.dll'))) { throw 'Application DLL is missing.' }
```

Package with `tar.exe` so ZIP entries use Linux-compatible separators:

```powershell
$package = Join-Path $env:TEMP "$app-repair.zip"
Remove-Item $package -Force -ErrorAction SilentlyContinue
tar.exe -a -c -f $package -C (Resolve-Path $publish).Path .
$packageEntries = @(tar.exe -tf $package)
if ($packageEntries -match '\\') { throw 'ZIP contains backslash entries.' }
if ($packageEntries -match '(^|/)artifacts(/|$)') { throw 'ZIP contains generated artifacts.' }
if (-not ($packageEntries -match '(^|/)CommonUnderstanding\.dll$')) { throw 'ZIP is missing the application DLL.' }
```

## 7. Deploy Once

```powershell
az webapp deploy --resource-group $resourceGroup --name $app --src-path $package `
    --type zip --clean true --restart true --async false --output json
```

Do not issue a second deployment while OneDeploy is still running. This B1 app can take more than two minutes to cold start.

## 8. Prove Recovery

Repeat the exact failing route and its control route. Require expected status, content type, and non-empty data where applicable.

Download a fresh log archive, stream the current container log with `tar.exe -xOf`, and restrict analysis to the actual post-restart timestamp. Require:

- zero matches for the original exception;
- zero `Unhandled exception`, `SqlException`, or `fail:` entries;
- expected SQL markers when relevant, such as `OPENJSON(@__candidateIds_0)`;
- App Service state `Running`.

Do not scan the entire retained archive without a timestamp boundary; historical errors will produce false failures.

## Decision Rules

- Exact application stack frame found: inspect and test that method; stop broad investigation.
- `ReadOnlySpan<Guid>` before SQL: replace EF-captured `Guid[]` with `List<Guid>` at equivalent query sites.
- `Invalid column` or `Invalid object`: inspect migration history and model/migration ownership.
- SQL availability/login error: treat as database connectivity or credential failure, not a package defect.
- Package upload succeeds but site fails: inspect startup logs before redeploying.
- Smoke route succeeds and the bounded post-restart log window is clean: incident is closed.

## GROW

- Update `.mex/ROUTER.md` only with durable production state.
- Add newly discovered repeatable pitfalls to this runbook.
- Run `mex log --type decision "<cause, repair, and production proof>"` when the rationale matters.