---
name: architecture
description: How the major pieces of this project connect and flow. Load when working on system design, integrations, or understanding how components interact.
triggers:
  - "architecture"
  - "system design"
  - "how does X connect to Y"
  - "integration"
  - "flow"
edges:
  - target: context/stack.md
    condition: when specific technology details are needed
  - target: context/decisions.md
    condition: when understanding why the architecture is structured this way
  - target: context/setup.md
    condition: when running the application or diagnosing an environment boundary
  - target: patterns/add-mvc-feature.md
    condition: when extending a request, service, persistence, or real-time flow
  - target: patterns/change-ai-integration.md
    condition: when changing the AI orchestration boundary
  - target: patterns/debug-background-processing.md
    condition: when tracing deferred work through queues, services, persistence, and notifications
# Broad overview: keep this empty unless a claim depends on a few specific symbols.
# Entry shape: { node: "function:<tier-1-id>", fingerprint: "mh:64:<hex>" }
grounds_to: []
last_updated: 2026-12-31
---

# Architecture

<!-- Read broad, ground tight. Architecture usually grounds sparsely. When a
     specific symbol is worth navigating to, use this inline form:
```markdown
[`someFunction()`](mex://function:<tier-1-id>)
```
-->

## System Overview
Browser and embedded widget requests enter the ASP.NET Core MVC application through controllers and SignalR hubs.
Controllers coordinate discovery, debate, social argument, account, and understanding-graph workflows through injected services.
Services apply domain logic, persist state through EF Core, and invoke AI orchestration through Microsoft Semantic Kernel.
Runtime configuration selects SQL Server or PostgreSQL for persistence and selects a configured AI provider/model.
Background workers handle deferred social analysis and scoring so expensive AI work does not block interactive requests.
Periodic database-backed workers check a process-local recent-user activity gate before opening EF Core scopes; dynamic requests refresh the gate, while queue-driven response processing remains independent.
Razor views and static JavaScript render the result; SignalR pushes voting, debate, discovery, chain, and reputation updates to connected clients.
Default-on analytical containment suppresses unsupported generated assessments and proposed-relation recommendation/tensor inputs without deleting stored records. Discovery answers and correction/publication actions are validated before queued work or public writes; private argument and discovery operations enforce caller ownership.
A separate local-only Razor Pages project reads App Service, Azure SQL, and Foundry model-call/token metrics from Azure Monitor through the developer's Azure identity, plus sanitized endpoint counts from retained `AppServiceHTTPLogs` in Log Analytics and optional bounded production SQL queries through a read-only user secret. It has no automatic polling, so viewing operations data does not continuously prevent SQL serverless auto-pause.

## Key Components
- **Community Action module** — the [AnythingApp integration plan](../../docs/2026-12-29_community-action-integration-plan.md) documents the request board, source six-phase theory, population-based profession targets, industrial supply chains, illustrative parent/child community directory, and private job-loss intake. It uses CU login and Azure SQL. Catalog assumptions are bundled with the app, not imported as live staffing or affiliations. The transition adviser uses the shared Semantic Kernel provider chain and usage policy only after explicit consent; its input is limited to structured intake selections and its reply does not enter CU chat or journals. Job search filters are applied locally to bounded, attributed feed metadata cached in memory on demand; no intake text or search terms are sent to feed providers.
- **World Events briefing** — signed-in `/world-events` renders current reviewed accounts, indexed coverage, comparable-window trends, explicit private relevance and guided reflection; `/world-events/articles` retains search and pagination. No model calls run on page navigation. Private passage matches are editor leads, not fact-check outcomes. See the [briefing plan](../../docs/2026-12-28_world-events-executive-briefing.md) and [collection runbook](../../docs/2026-12-25_understanding-feed-collection.md).
- **Discovery and belief modelling** — adaptive conversations extract belief signals and update confidence-bearing worldview models; depends on AI orchestration and statistical services.
- **Social argument platform** — structured arguments, votes, replies, chains, debate rooms, reputation, badges, and a multi-lane feed ranker that blends personal interest, growth fit, collective value, exploration, and diversity while persisting user controls and engagement events; depends on EF Core, background workers, and SignalR hubs.
- **Recommendation projections** — SQL-backed argument and user features support bounded candidate retrieval without rebuilding the social graph during feed requests. Durable work rows drive an activity-gated projection worker, indexed serving hydrates only the selected page, and a bounded process-local channel writes lossy impression telemetry asynchronously. A configuration flag keeps the legacy ranker available as a fallback during rollout.
- **Baseline content generation** — a bounded hosted worker selects canonical belief systems, generates common arguments through the shared Semantic Kernel fallback chain, publishes them under an explicitly marked AI service account, and invokes the same decomposition and adjudication service used by human social posts. Stable source keys make publication resumable and idempotent.
- **Understanding graph** — connects propositions, arguments, evidence, contradictions, syntheses, and snapshots for exploration. A database-derived static skeleton is embedded for an immediate first paint, the browser loads the latest versioned skeleton and incrementally enriches visible regions from live graph endpoints as the user zooms, and a freshness-driven hosted worker regenerates stale skeleton files after user activity becomes quiet without running AI analysis.
- **Reference framework library** — imports versioned normative PDF, HTML, and text corpora into shared or multi-owner frameworks, automatically includes the authenticated importer, validates owner account IDs before extraction or AI work, decomposes bounded text chunks through the argument pipeline, stores embedded atomic propositions, and persists fit/tension classifications against analytical propositions or social arguments using the understanding graph's relationship thresholds. Cookie principal validation rejects sessions whose account row has been removed.
- **Public landing pages** — the Conversation and Live Map shells may render as guests if SQL Server returns `40613` after bounded account validation retries. This neither authenticates the visitor nor deletes or renews their cookie; protected requests still require account verification. The Live Map shell does not need live SQL counts to render the prebuilt graph.
- **Azure reference services** — reference-framework source uploads and private project JSON exports are archived to versioned Blob containers. A managed-identity Azure AI Search index retrieves candidate propositions for the strongest-match display while the existing local cosine scores and persisted fit/tension relationships remain authoritative. The separate one-time `public-social-arguments` index contains 95 public-feed records with 256-dimensional local character-ngram vectors. The deployed Live Map node and linked argument detail pages retrieve ranked candidate IDs, then confirm current visibility and display text from the bounded public feed; Search text is never used as a display fallback. Similar wording is not agreement, and no ongoing index sync is configured. The isolated milestone database currently has no graph nodes or feed items, so this UI path has not yet been exercised with data.
- **Azure configuration and operations** — App Configuration supplies feature settings after its managed-identity role is enabled; Azure Monitor OpenTelemetry exports application telemetry. A daily hosted worker queries Cost Management for prior-day per-workload spend, retries transient 429/503 responses with bounded delays, surfaces query errors, and logs the $1.05 USD floor result.
- **Schwartz classifier** — worldview chain changes call a private VM-hosted classifier API. The classifier vector, chain mutation, union of Schwartz values, and embedding centroid are saved together so a remote failure does not persist a partial worldview update.
- **Provenance and source trust** — links evidence to normalized publishers with reliability, bias, expertise, verification, correction, and retraction metadata; trust modifies adjudication weights and is visible beside evidence. An activity-gated worker can opt in to Crossref ingestion for configured topics, embed the resulting local corpus, and create grounded support/contradiction suggestions for recent propositions. The owner-only manual search path refreshes the configured provider when the corpus is empty, then reports its result through page alerts. Suggestions cannot become evidence until the argument owner explicitly confirms them.
- **Wikipedia first pass** — defaults on for conversation turns and shared argument decomposition. The configured AI chain plans public-topic searches and compares claims against candidate cited Wikipedia passages; only short search terms go to Wikimedia. Formal analysis stores revision-pinned reference leads on the central claim, separate from evidence and confidence; editing the analysis text clears stale leads. No cited external source is fetched or independently verified.
- **Understanding Feed** — World Events rereads the latest worker snapshot on navigation, including browser history restores, without triggering source polling. The listing searches the full bounded edition and shows 30 cards per page, newest-first; export selection still preserves reviewed cards. Reader and exporter accept up to 2,000 cards and 8 MiB; deploy the reader before increasing exports. The external source directory does not enroll an RSS source, clear it for analysis, or create story cards. Separately, the enabled GDELT projection adds recent direct publisher links using descriptive URL labels and a distinct IndexedAt timestamp, without representing index times as publication dates or sending articles to AI. See the [collection runbook](../../docs/2026-12-25_understanding-feed-collection.md) for freshness checks and source restrictions.
- **Epistemic status and calibration** — labels analytical propositions with a reason for certainty or uncertainty independently of computed confidence, persists dated probability forecasts per user and optional owned worldview, resolves due outcomes through an administrator boundary, and computes mean Brier plus inverse calibration scores with explicit resolved sample counts for profile and worldview APIs.
- **World Briefing editorial highlights** — the optional scheduled Luna pass ranks developments from a bounded sample of exportable URL metadata and stores source references in the same atomic snapshot as the articles. It shares the worker digest token cap, checks references again at export and display, and does not run on navigation or confer verified status.
- **Semantic Kernel integration** — central AI boundary for local or hosted model providers; provider behavior is controlled by runtime configuration rather than direct calls from views.
- **ApplicationDbContext** — shared EF Core persistence boundary with SQL Server and PostgreSQL providers; migrations and provider-specific behavior must remain compatible with the selected deployment.
- **Local operations dashboard** — `CommonUnderstanding.Admin` aggregates cached adoption queries, Azure platform and Foundry AI compute metrics, sanitized Log Analytics endpoint counts, and process-lifetime availability observations without being deployed alongside the application.

- **Economic nodes** — the [Community Action analytics plan](../../docs/2026-12-30_community-action-analytics-plan.md) has a bundled example hierarchy separate from private node profiles and opt-in member listings. Geographic, thematic and federation requests require the receiving node to accept. Neither example parentage nor a member connection changes draft access or commits resources.

## External Dependencies
- **SQL Server / Azure SQL** — current hosted relational store and supported local provider through EF Core.
- **PostgreSQL via Npgsql** — alternate relational provider; pgvector-era data and diagnostic SQL scripts remain in the repository.
- **Ollama** — local AI runtime used for privacy-oriented development and self-hosting; normally reachable at `localhost:11434`.
- **Hosted OpenAI-compatible and Google model connectors** — optional Semantic Kernel connectors selected through configuration for hosted AI deployments.
- **Azure App Configuration, Azure AI Search, Blob Storage, Azure Monitor, and Cost Management** — optional managed-identity integrations used by the milestone deployment; local development retains the existing configuration and local scoring fallbacks.
- **Schwartz classifier VM API** — a private network service that computes the worldview value vector using the same shared calculator as the local fallback.
- **Redis** — optional distributed cache integration through `Microsoft.Extensions.Caching.StackExchangeRedis`.

## What Does NOT Exist Here
- There is no separate SPA repository: the user interface is Razor views and static assets served by the ASP.NET Core application.
- There is no separately deployed worker project: hosted background services run in the web application process.
- `CommonUnderstanding.Tests` provides focused xUnit coverage for activity gating and request-pipeline placement; broader integration and production smoke coverage remains limited.
- The generated `publish/`, `bin/`, deployment archives, and downloaded App Service logs are artifacts, not implementation sources.
