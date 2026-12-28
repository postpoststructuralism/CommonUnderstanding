---
name: decisions
description: Key architectural and technical decisions with reasoning. Load when making design choices or understanding why something is built a certain way.
triggers:
  - "why do we"
  - "why is it"
  - "decision"
  - "alternative"
  - "we chose"
edges:
  - target: context/architecture.md
    condition: when a decision relates to system structure
  - target: context/stack.md
    condition: when a decision relates to technology choice
  - target: context/setup.md
    condition: when a decision changes local or hosted configuration
  - target: patterns/change-ai-integration.md
    condition: when revisiting provider, model, fallback, or access-policy choices
  - target: patterns/change-database-schema.md
    condition: when revisiting SQL Server and PostgreSQL compatibility
  - target: patterns/deploy-azure.md
    condition: when a deployment changes production topology or provider choices
# Decisions usually ground sparsely; add only symbols that implement the decision.
# Entry shape: { node: "function:<tier-1-id>", fingerprint: "mh:64:<hex>" }
grounds_to: []
last_updated: 2026-12-20
---

# Decisions

<!-- If a decision names its concrete implementation point, link it as below;
     do not anchor vague concepts:
```markdown
[`someFunction()`](mex://function:<tier-1-id>)
```
-->

<!-- HOW TO USE THIS FILE:
     Each decision follows the format below.
     When a decision changes: DO NOT delete the old entry.
     Mark it as superseded, add the new entry above it.
     The history must be preserved — this is the event clock. -->

## Decision Log

  ### Keep the populated app as the only AZD application target
  **Date:** 2026-12-20
  **Status:** Active
  **Decision:** Target `common-understanding-v2` for the one-app consolidation; do not create another App Service or alter its database during preparation.
  **Reasoning:** The milestone app had an empty graph database and received the related-public-arguments deployment by mistake, while the existing app owns the populated graph. The additional services are intended to supplement that app.
  **Alternatives considered:** Keeping the milestone App Service as a second user-facing app was rejected. Migrating SQL data to the milestone S2 is separately gated because the cross-tier copy path requires high-privilege setup and temporary cost.
  **Consequences:** AZD now declares only the existing native .NET app service, and Bicep references its identity rather than creating a site or opening a SQL firewall. Local preparation is not a live deployment approval. Azure validation remains incomplete until unrelated Bicep drift is resolved and the approved service tag permits AZD target discovery.

  ### Allow only the APIM public IP through App Service restrictions
  **Date:** 2026-12-19
  **Status:** Active
  **Decision:** Retain the App Service deny-by-default policy and allow the APIM service tag plus the exact APIM public IPv4 as a `/32` via `APIM_PUBLIC_IP_ADDRESS`.
  **Reasoning:** AppLens showed APIM requests from `20.36.243.188` receiving `403 Ip Forbidden`; that address is the APIM resource's public IP and is absent from the East US 2 `ApiManagement` service-tag CIDRs. The existing Front Door backend tag works for `/health`.
  **Alternatives considered:** Removing deny-all or allowing broad Azure IP ranges was rejected; the additional rule is restricted to the APIM address.
  **Consequences:** The `/32` rule is live and the APIM-forwarded schema endpoint returns HTTP 200. Refresh `APIM_PUBLIC_IP_ADDRESS` if APIM is recreated; retain default deny.

  ### Split startup-credit workloads across East US 2 and Central US
  **Date:** 2026-12-19
  **Status:** Active
  **Decision:** Keep the dedicated milestone group separate from production, retain general workloads in East US 2, place SQL S2 and AI Search Basic in user-approved Central US, and stage App Configuration values until its store-scoped Data Owner role propagates.
  **Reasoning:** The East US/East US 2 attempts encountered SQL regional provisioning and capacity failures; Central US quota checks showed capacity for SQL and Basic Search. The cross-region fixed estimate is $447.94/month including Blob against the CAD 644 alert budget.
  **Alternatives considered:** Retrying unavailable East US capacity or deleting the current partial deployment was rejected. Permanent broad App Configuration access was rejected in favor of temporary store-scoped access and explicit cleanup.
  **Consequences:** The group is active and billable. SQL S2 is migrated, 21 App Configuration keys and the Foundry secret are in place, the web/classifier deployment and API checks passed, and temporary deployment roles are removed. Teardown requires fresh user confirmation.

  ### Run production SQL as paid serverless for agent activity
  **Date:** 2026-12-19
  **Status:** Active
  **Decision:** The user authorized disabling `useFreeLimit` on production database `CommonUnderstanding`, retaining GP_S_Gen5_2 serverless, its 0.5–2 vCore range, and the existing 60-minute inactivity auto-pause.
  **Reasoning:** The production database exhausted its December free allowance, and the user expects agent-generated content to increase future activity. Central US retail compute is $0.62611/vCore-hour; approximately $2/day is a target, not a cap. Eligible Azure SQL charges may use remaining startup credits, but the active credit balance wasn't verified.
  **Alternatives considered:** Waiting for the monthly free allowance to renew was rejected. `BillOverUsage` was avoided because Microsoft documents that it cannot be switched back to `AutoPause`.
  **Consequences:** The production database is billable when active and auto-pauses after inactivity; the milestone CAD 644 budget does not cover it. Direct SQL extraction was blocked by changing client egress, and its temporary `/32` rule was removed and verified absent. The authorized backfill instead read 95 public, non-shadow-banned arguments from the production app feed and indexed their public text plus 256-dimensional local vectors into the separate `public-social-arguments` index; author IDs were omitted. A vector smoke test passed and the temporary index-scoped Search Data Contributor role was removed. No SQL firewall change was needed for this import. The feed response provides no total count, and no ongoing sync is configured.

  ### Use the production public feed for the one-time Search import
  **Date:** 2026-12-20
  **Status:** Active
  **Decision:** Populate `public-social-arguments` from the production app's public feed rather than direct SQL, including only the public non-shadow-banned records returned by that endpoint and omitting author IDs.
  **Reasoning:** Direct SQL access failed as the client's egress rotated between addresses and a firewall change was not needed once the correct source was identified. The earlier empty feed response came from the milestone app and its empty database, not production. The production endpoint returned 95 unique arguments. The app's existing local deterministic embedding is 256-dimensional, so the separate index was recreated at that dimension and populated with `local-char-ngram-v1` vectors without paid model inference.
  **Alternatives considered:** Adding a broad or changing SQL firewall range was rejected. Reusing the 1536-dimensional schema would not match the app's available local embedding generator.
  **Consequences:** The index contains 95 returned documents and passed a vector smoke test; no total feed count was available, so exhaustiveness is unverified. Remove temporary Search data-write permissions after imports and add a separate sync path before relying on ongoing freshness.

  ### Send PowerShell Cost Management requests with Invoke-RestMethod
  **Date:** 2026-12-19
  **Status:** Active
  **Decision:** The manual workload-cost report obtains its ARM token from Azure CLI and submits the JSON body through `Invoke-RestMethod`; the hosted worker uses its existing `HttpClient` path with bounded 429/503 retries.
  **Reasoning:** `az rest --body` returned `Invalid query definition, Dataset is invalid or not supplied` for the PowerShell payload, while a direct HTTP request and the two-day report completed successfully. Cost Management returned no workload rows for 2026-12-17/18, so the displayed zeros may reflect billing-data latency rather than actual spend.
  **Alternatives considered:** Continuing to pass the serialized JSON body through `az rest` was rejected; interpreting missing rows as verified zero spend was rejected.
  **Consequences:** Use the direct HTTP path for manual reports, treat missing rows as below-floor/unverified, and do not claim a 60-day streak until actual daily cost records are available.

  ### Use an alphanumeric Front Door WAF policy name
  **Date:** 2026-12-19
  **Status:** Implemented
  **Decision:** Name the Front Door WAF policy `wafcommonunderstandingdevbb19`, using letters and digits only.
  **Reasoning:** The original hyphenated name failed with `Policy ArmResourceId has incorrect formatting`; the same failure persisted after aligning the WAF/security-policy API versions with Microsoft's quickstart. Public examples of this exact error identify hyphenated WAF policy names as invalid. The alphanumeric name provisioned successfully.
  **Alternatives considered:** Removing the approved WAF/rate-limit policy or changing its SKU/rules was rejected; further API-version changes alone did not address the repeated failure.
  **Consequences:** The alphanumeric policy and association provisioned successfully. Do not change the WAF behavior or SKU.

  ### Use supported Front Door API versions for WAF provisioning
  **Date:** 2026-12-19
  **Status:** Implemented
  **Decision:** Use `Microsoft.Network/FrontDoorWebApplicationFirewallPolicies@2022-05-01` and `Microsoft.Cdn/profiles/securityPolicies@2021-06-01`, matching Microsoft's Front Door WAF quickstart API versions.
  **Reasoning:** The first latest-version deployment failed with `Policy ArmResourceId has incorrect formatting`. The supported versions pass Azure validate/what-if and match Microsoft's quickstart, but a repeated live failure showed the API versions were not the root cause; the WAF name is being corrected separately.
  **Alternatives considered:** Removing the approved WAF/rate-limit configuration or changing the Front Door SKU was rejected.
  **Consequences:** The supported API versions and alphanumeric policy name provisioned successfully; do not change SKU or rule behavior without user approval.

  ### Retarget startup-credit workloads to East US 2 and stage App Configuration data
  **Date:** 2026-12-19
  **Status:** Superseded by "Split startup-credit workloads across East US 2 and Central US"
  **Decision:** Keep the disposable environment isolated from production, retarget it from East US to user-approved East US 2 after SQL server provisioning was rejected, and use ARM pass-through with staged key-value deployment for App Configuration.
  **Reasoning:** The failed East US attempt exposed a regional SQL service capacity restriction. App Configuration local authentication disablement also prevents ARM data writes unless pass-through is enabled and the deployer has a store-scoped data role.
  **Alternatives considered:** Retrying East US without correcting the SQL service error was rejected. Enabling local/key authentication for App Configuration was rejected in favor of pass-through. Permanent broad data-owner access was rejected; a temporary store-scoped assignment is removed after setup.
  **Consequences:** The original East US 2-only estimate was $448.67/month including Blob. The later approved Central US split has a refreshed $447.94/month fixed estimate; create the store/role before key-values, wait for role propagation, then explicitly delete temporary roles after values and images are deployed.

  ### Isolate startup-credit workloads from production
  **Date:** 2026-12-18
  **Status:** Superseded by "Retarget startup-credit workloads to East US 2 and stage App Configuration data"
  **Decision:** Deploy the credit-milestone workloads only in a dedicated disposable East US resource group, leaving existing production App Service and SQL resources untouched.
  **Reasoning:** The application has no production users in this environment, and the milestone requires bounded cost without HA or scale investment.
  **Alternatives considered:** Reusing the production resource group or changing production hosting/database SKUs was rejected because it would mix teardown and cost scope with active production.
  **Consequences:** Use an isolated Bicep/AZD plan and $450/month alert budget; never target production resources.

  ### Keep local reference scores authoritative while using Azure AI Search for candidates
  **Date:** 2026-12-18
  **Status:** Active
  **Decision:** Azure AI Search retrieves likely strongest-match candidates, while the existing local cosine calculations continue to determine scores, classifications, counts, and persisted relationships.
  **Reasoning:** Search provides a real vector-retrieval path without changing the established fit/tension semantics or truncating persisted classifications to the service's nearest-neighbor result limit.
  **Alternatives considered:** Making Azure AI Search scores authoritative was rejected because its ranking score is not the application's cosine similarity; replacing the full classification list with top-k results would change stored counts and user-visible fit scores.
  **Consequences:** Keep the 256-dimensional index synchronized from stored proposition embeddings; compute and persist every match locally; use indexed candidates only for the bounded strongest-match display.

  ### Load SocialView detail through bounded independent fragments
  **Date:** 2026-09-19
  **Status:** Active
  **Decision:** Render an authorized scalar shell, load summary and social context concurrently, then load persisted analytical collections through a deferred fragment backed by separate bounded queries.
  **Reasoning:** The prior monolithic include graph either serialized slow child commands with split queries or multiplied sibling collections into a large joined materialization with a single query. Independent fragments expose useful content early, isolate failures, and keep database work bounded; a direct relationship predicate also avoids the measured cold SQL Server `OPENJSON` plan on syllogisms.
  **Alternatives considered:** One giant `AsSingleQuery` was rejected after exact-route concurrency tests reached 27-55 seconds; broad `AsSplitQuery` had repeatable 25-second child commands; generating fresh AI analysis during GET navigation was rejected because persisted analysis already exists and page reads must not incur model work.
  **Consequences:** Every fragment must independently authorize access, GET navigation only retrieves persisted analysis, collection expansion must remain explicit and bounded, and performance validation must use the exact route plus cold and concurrent requests.

  ### Load SocialView source analysis with one EF query
  **Date:** 2026-09-19
  **Status:** Superseded by "Load SocialView detail through bounded independent fragments"
  **Decision:** Use `AsSingleQuery` for the source-analysis include graph after split-query child commands appeared slow.
  **Reasoning:** An isolated warm measurement completed quickly and initially suggested the joined graph was the safer shape.
  **Alternatives considered:** The existing split query was rejected because several child commands stalled in the initial reproduction.
  **Consequences:** Superseded because exact-record cold and concurrent validation showed severe Cartesian materialization amplification and exposed that a separate `OPENJSON` query shape was responsible for another repeatable 25-second delay.

  ### Require human confirmation for external evidence matches
  **Date:** 2026-09-14
  **Status:** Active
  **Decision:** Store external literature locally and permit automated retrieval and classification, but create only pending suggestions until the argument owner explicitly confirms one.
  **Reasoning:** Retrieval similarity and model classification are useful discovery aids but are not reliable enough to silently alter an argument's evidence or confidence.
  **Alternatives considered:** Automatically accepting high-confidence matches was rejected because model confidence does not establish evidentiary correctness; synchronous ingestion during argument submission was rejected because external API, embedding, and AI latency would block the request path.
  **Consequences:** Crossref egress is opt-in through `Provenance:Enabled`, periodic work is activity-gated and bounded, accepted suggestions retain corpus/source provenance, and only confirmation triggers evidence creation and re-adjudication.

  ### Precompute recommendation features in SQL-backed projections
  **Date:** 2026-09-06
  **Status:** Active
  **Decision:** Materialize reusable argument and user recommendation features in provider-neutral relational projections, retrieve bounded candidate pools, and retain the online ranker behind a feature-flagged legacy fallback.
  **Reasoning:** Rebuilding graph, voter, history, and expertise signals while eagerly hydrating broad argument collections made feed latency scale with the corpus instead of the requested page size.
  **Alternatives considered:** Caching the existing broad query would preserve its invalidation and memory-growth problems; introducing a separate vector or search service was deferred because SQL projections provide the needed intermediate scale with less operational complexity.
  **Consequences:** Mutation boundaries should enqueue durable refresh markers, stale sweeps remain a correctness backstop, request-time work must stay bounded, only lossy impression telemetry may use the process-local channel, and indexed serving remains disabled until projections are backfilled and measured.

  ### Retain HTTP access logs for local endpoint diagnostics
  **Date:** 2026-08-30
  **Status:** Active
  **Decision:** Keep aggregate request totals in Azure Monitor metrics and source endpoint drill-down from sanitized `AppServiceHTTPLogs` retained in the existing Log Analytics workspace.
  **Reasoning:** App Service request metrics do not contain route dimensions, while HTTP access logs provide method, path, status, and duration without adding production database traffic.
  **Alternatives considered:** Inferring endpoints from aggregate metrics was impossible; adding Application Insights was rejected as unnecessary for this bounded diagnostic need.
  **Consequences:** The `LocalOpsHttpTraffic` diagnostic setting must remain enabled, detailed history starts only when logging is enabled, ingestion can lag, query strings stay excluded, and identifier-shaped path segments are normalized before display.

<!-- Document key decisions using the format below.
     Include decisions that: are non-obvious, have important constraints,
     or where the reasoning prevents future mistakes.
     Do not document every decision — only ones where "why" matters.
     Minimum 3 decision entries during initial population. If you cannot identify 3,
     write placeholder entries with "[TO DETERMINE]" and explain what decision is pending.

     Format for each entry:

     ### [Decision Title]
     **Date:** YYYY-MM-DD (check git history for real dates when possible)
     **Status:** Active | Superseded by [title]
     **Decision:** [What was decided, in one sentence]
     **Reasoning:** [Why this was chosen]
     **Alternatives considered:** [What else was considered and why it was rejected]
     **Consequences:** [What this means for the codebase going forward]

     Example:

     ### Use PostgreSQL for all persistent storage
     **Date:** 2024-03-01
     **Status:** Active
     **Decision:** All persistent data lives in PostgreSQL, no secondary databases.
     **Reasoning:** Simplicity — one database to operate, backup, and reason about.
     **Alternatives considered:** Redis for sessions (rejected — adds operational complexity for minimal gain), MongoDB for user preferences (rejected — relational model fits our data).
     **Consequences:** No caching layer at database level. Application-level caching if needed.

     Example of a superseded entry:

     ### Use Redis for session storage
     **Date:** 2024-02-15
     **Status:** Superseded by "Use PostgreSQL for all persistent storage"
     **Decision:** Store user sessions in Redis.
     **Reasoning:** Fast read/write for session data.
     **Alternatives considered:** PostgreSQL (chosen later due to operational simplicity).
     **Consequences:** ~~Requires Redis infrastructure alongside PostgreSQL.~~
     **Superseded because:** Maintaining two data stores added operational complexity
     without meaningful performance benefit for our scale. -->

  ### Use SQL Server for the hosted deployment while retaining PostgreSQL support
  **Date:** 2026-07-28
  **Status:** Active
  **Decision:** Production selects SQL Server/Azure SQL, while development configuration and packages retain PostgreSQL as a supported provider.
  **Reasoning:** Azure SQL aligns with the current hosted environment, while existing PostgreSQL data and workflows still need a migration path.
  **Alternatives considered:** PostgreSQL-only deployment was previously used; removing PostgreSQL support was rejected because provider-specific data and diagnostics remain active.
  **Consequences:** Persistence changes must be checked against both providers, and production settings must not be assumed to match local settings.

  ### Select AI providers at runtime through Semantic Kernel
  **Date:** 2026-05-12
  **Status:** Active
  **Decision:** AI calls go through Semantic Kernel with configurable hosted providers/models and an Ollama fallback instead of being hard-wired to one model host.
  **Reasoning:** Hosted deployment needs reachable AI services, while local/self-hosted development benefits from Ollama privacy and resilience.
  **Alternatives considered:** Ollama-only operation was the original design but cannot run inside Azure App Service; direct provider SDK calls would duplicate orchestration and fallback logic.
  **Consequences:** AI features must honor runtime configuration, access limits, secondary fallback, and empty-secret handling.

  ### Keep interactive discovery non-blocking
  **Date:** [TO DETERMINE]
  **Status:** Active
  **Decision:** User responses are queued for background analysis and the next question is served from a prefetch queue whenever possible.
  **Reasoning:** AI response latency must not stall the discovery loop.
  **Alternatives considered:** Synchronous analysis before returning the next question was rejected because it produced multi-second waits.
  **Consequences:** Queue depth, scoped dependency lifetimes, graceful shutdown, and fallback behavior are part of feature correctness. The exact introduction date requires targeted history for `ResponseProcessingQueue.cs`.
