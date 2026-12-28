# The Understanding Feed: from world news to common understanding

**Date:** 2026-12-25 · **Status:** Proposed product and engineering specification · **Version:** 1.0

## 1. Product decision

Use news to help people discover where their understandings overlap, where they diverge, and what might clarify the difference. The opening screen shows events. The durable unit of exploration is a **question**. The evidence of progress is whether people can represent one another fairly, even if neither changes their conclusion.

A reader should be able to leave a story saying: *We agree on this much. Here is the first point at which our reasoning differs. Here is something we could check, clarify, or reconsider together.*

**Required:** worldwide discovery, mainstream and independent reporting, source attribution, private reflection, explicit consent for comparison, correctable interpretations, and a useful path without paid APIs. **Not goals:** an automated arbiter of truth, political profiling, forced consensus, a replacement for journalism, or engagement maximization.

All components and thresholds below are proposals unless identified as existing. Pilot defaults are adjustable; they are not measured results.

## 2. Four distinct views of understanding

| View | What it represents | What it must not imply |
|---|---|---|
| Individual | A person's confirmed positions, reasons, uncertainties and conditions, including ideas not yet represented elsewhere | A complete model of the person |
| Collective | A permission-filtered map of questions, claims, evidence, competing explanations and expressed perspectives | That a mapped claim is endorsed or true |
| Consensus | A dated distribution of explicit responses within a named participating group | That participants represent the public or that a majority is correct |
| Common understanding | Shared premises and mutually recognized accounts of remaining differences | That agreement is necessary or that a machine can certify comprehension |

The personal graph is **not a subset that must fit the collective graph**. Matching is partial and many-to-many. Preserve a person's own wording and unmatched ideas. A blank region on either map can mean missing information, not opposition. A minority perspective can reveal a missing condition in the shared question itself.

Keep three signals independent throughout storage, ranking and presentation: evidence about a claim, participant endorsement of it, and recognition of another person's reasoning. Never combine them into a single truth or understanding score.

## 3. Reference journey: one event, two perspectives

The following example is fictional. Use it as an end-to-end acceptance fixture.

1. **Discover.** A city announces a dedicated bus lane. A local newspaper, a national broadcaster and a community outlet cover the proposal. The feed groups them under one event and asks: *Will the change make commuting easier for people who work along this route?*
2. **Reflect privately.** Before seeing a poll, Mira writes, *I support faster buses, but the last one leaves before my shift ends.* The app proposes two statements: support for faster journeys and a condition about service hours. Mira edits and confirms them. Nothing is published.
3. **Find overlap.** Sam has shared a preference for the lane because unreliable travel puts jobs at risk. Both confirm that workers need dependable transport. The app does not infer Sam's view about late shifts.
4. **Locate the difference.** Sam's estimate concerns peak-hour riders. Mira is discussing night workers. The first bridge is a scope clarification, not an argument that one person is wrong. The original question branches into peak-hour reliability and late-shift access.
5. **Check understanding.** With mutual consent, each writes a short account of the other's concern. Mira rejects *opposes bus lanes* and corrects it to *supports the lane but needs late service*. Sam revises; Mira confirms. Sam must separately validate Mira's account of his view.
6. **Revisit.** A revised timetable adds late weekday service. The feed links it to the original condition, flags weekends as unresolved and asks Mira whether her view has changed. It never updates her position automatically.

**Expected outcome:** one persistent question with two scoped branches, traceable sources, two private histories, and, if both confirm, a record of mutual recognition. No vote change is required. A third reader can explore the public evidence without seeing either private history.

## 4. Reader experience

### 4.1 Feed and controls

Make **World Events** the default, available to guests without a profile. Provide chronological ordering, region of event, publisher location, language, topic, date and source filters. Show active filters, the latest successful refresh and partial coverage warnings. Keep an accessible list view; graph navigation must never be required.

Signed-in readers can opt into the following lenses. All draw from the same eligible public reporting; private annotations are rendered only for their owner.

| Lens | Inclusion rule | Reader action |
|---|---|---|
| Where we agree | Explicit shared premise across different stated conclusions | Inspect how each conclusion follows |
| Where we diverge | Confirmed, comparable positions differ on a named premise | Inspect the first difference on a reasoning path |
| What I may be missing | A relevant perspective, source or condition is not mapped in my account | Explore, mark as known, or dismiss without declaring a belief |
| Developments that matter to me | New evidence, correction or decision touches a followed question | Compare versions and optionally revise |
| Unresolved questions | A material issue lacks evidence, stakeholder input or a clear definition | Suggest a source, clarify the question or follow it |

Every recommendation offers **Why this?**, **Not relevant**, **Mute topic**, and a return to chronological coverage. Explain selection in ordinary language, such as *You asked about weekend service; this proposal changes Saturday hours*. Never label users with an inferred ideology. With no profile or no eligible matches, fall back to World Events without inventing gaps.

### 4.2 Event card and detail

- **Card:** neutral event label, place, event date versus last update, coverage languages, outlet count and known reporting origins, one open question, and a visible correction marker. Unknown origin counts stay unknown.
- **Primary actions:** Compare coverage, Add my perspective, Explore the question. Save and follow are separate from endorsement. Opening a source links to the original publication.
- **Compare coverage:** align attributed claims side by side. Distinguish shared reporting, material differences, unavailable coverage and contrary evidence. Silence in an article is not a rebuttal. Show ownership, syndication, source type and original language where known.
- **Question detail:** show reported facts, evidence, interpretations, assumptions, open issues and affected stakeholders. Offer a plain-language summary with expandable citations and a link to the corresponding graph neighborhood. Label generated or translated text. Never fabricate a missing viewpoint.
- **Reflection:** accept free text or structured responses. Show an editable interpretation beside the original. Confirm each proposition independently. Permit skipping, undoing, splitting, qualifying and adding an unmapped idea. Aggregate viewpoints are available on demand, not required before reflection.
- **Discussion:** create a draft linked to the question, selected claims and citations. Preview exactly what will be shared. A news item must not create a public argument or a user endorsement on import.

Support keyboard navigation, screen-reader labels, text alternatives for visual differences, right-to-left text, localized timestamps and non-color status indicators. Preserve unsent drafts when a source changes; ask for review rather than discarding edits.

## 5. From reporting to a persistent graph

### 5.1 Distinguish events, questions and claims

An **article** is a publication. An **event** is a bounded occurrence. A **question** can span many events and years. An **assertion** records who said what, where and when. A **proposition** is the scoped idea to which assertions and positions can refer. Multiple sources reporting a claim do not establish its truth.

For example, an announcement, a subsequent vote and an implementation review are separate events linked to the same transport question. A new date on a syndicated copy is not a new event. An article covering multiple events may link to each.

Classify an assertion as observation, definition, interpretation, causal explanation, prediction, value, proposed action or underlying assumption. Represent evidence as a separately attributed relationship that supports, challenges or contextualizes a proposition. A report that *the mayor predicts faster travel* supports the fact that a prediction was made, not that travel will be faster.

### 5.2 Matching and revision rules

1. Generate candidates using normalized text, entities, geography, dates, units and topic. Start with language-specific lexical similarity and curated aliases. Use the existing graph for candidate retrieval, not automatic equivalence.
2. Check actor, population, time, quantifier, negation, modality and conditions. Never collapse *some* into *all*, *may* into *will*, or a historical claim into a present one. Preserve differences in definition and translation.
3. Record `equivalent`, `narrower`, `broader`, `related`, `incompatible` or `unmapped`, with rationale, version and review status. Only approved equivalent mappings transfer a position into a comparison. Relatedness alone never implies agreement.
4. Route ambiguous public merges to review. Allow merge reversal and event splitting without losing attribution, follows or stable links. Personal mappings require owner confirmation. A rejected suggestion stays rejected for that version.
5. Version changes rather than silently rewriting history. When a correction invalidates a mapping, mark affected comparisons stale, recompute public projections and invite affected readers to review. Retain attribution to the corrected source subject to removal obligations.

### 5.3 Personal positions and consensus

Store `accept`, `reject`, `partially_accept`, `conditional`, `uncertain` and `not_applicable` as explicit choices. `unexplored` is a display state for missing input, never a stored vote. A partial position should identify the accepted part; a conditional position should retain its condition. Allow optional confidence, reasons and evidence without requiring disclosure.

For each exact proposition version and cohort, count only the latest eligible, explicitly opted-in response per person. Show counts by state, denominator, scope and date. Exclude nonresponses and show `not_applicable` separately. Do not silently convert qualified positions to yes/no. Suppress public breakdowns below 10 eligible participants in the pilot and prohibit arbitrary small-cohort filtering. No claim of population representativeness. Never use source volume as a proxy for participant consensus.

## 6. Bridge discovery

A bridge is a **specific, testable invitation** tied to a question, not a generic request to hear the other side. The system may suggest one; participants decide whether it is fair and useful.

### 6.1 Selection procedure

1. Load the reader's confirmed, permitted positions and the public or explicitly shared comparison material. Restrict traversal to the question and its immediate premises; start with two hops and a bounded candidate count.
2. Align compatible proposition versions. Separate known overlap, explicit conflict, differing scope, missing input and uncertain mapping. Two different conclusions by themselves do not establish conflicting premises.
3. Trace each conclusion back toward shared premises. On each path, select the earliest supported difference after shared ground. Stop at missing links, track visited nodes, and expose alternate paths rather than inventing a unique root cause.
4. Prefer a bridge with a clear rationale, relevant evidence and a question the reader can answer. When no overlap is established, ask for clarification rather than asserting shared values. When evidence is one-sided, show its limits without manufacturing balance.
5. Present one invitation with **Accurate**, **Correct this**, **Explore**, **Skip** and **Do not suggest again**. Suppress repeats until a material input changes; honor permanent dismissals. A correction changes the interpretation, not the user's underlying belief.

| Difference | Bridge | Example prompt |
|---|---|---|
| Definition | Compare meanings | What counts as affordable housing here? |
| Scope or experience | Identify who, where and when | Does this cover workers finishing after midnight? |
| Factual claim | Compare dated primary evidence | Which timetable applied on the date in question? |
| Causation | Compare mechanisms and alternatives | What observation would distinguish these explanations? |
| Prediction | Agree on a measurable outcome and review date | Which travel times should we compare after six months? |
| Assumption | Make a condition explicit | Would the proposal work without additional service? |
| Value | Describe the trade-off without ranking people | Which burden should this decision avoid first? |
| Solution | Search for alternatives serving a shared aim | Could a different schedule meet both needs? |
| Unmapped perspective | Invite a missing account | Whose experience is absent from this question? |

### 6.2 Recognition protocol

Solo exploration can compare a person's view with published arguments. Label it **self-assessed**. Never claim a publisher or another user has validated the result. For a paired exchange, require both participants to accept the invitation, select shareable material and have access to block, report and leave controls.

Record each direction independently: `draft → submitted → needs_revision → resubmitted → recognized`. Allow direct recognition, withdrawal or expiry. The person represented controls the recognition decision. Count mutual recognition only when both directions are current and recognized for the same exchange. A changed position marks the associated account outdated; retain historical achievement separately where consent permits. Never publicly rank people by recognition or agreement.

## 7. Global sourcing and budgeted analysis

**Coverage goal:** Analyze every distinct report from approved sources that we can lawfully process, and use that analysis to track as many current events as the source set reveals. Publication is selective; it is not the analysis queue. Report what outlets are covering and how their framing changes over time, not what the public supposedly believes. In a deployment with no users, there is no user sentiment or consensus to measure.

**The feed is a view, not the knowledge base.** A report can inform the internal event model without ever getting a story card. Separate permission to collect and process from permission to display. When processing is permitted, prefer substantive source content over headlines alone; record input scope explicitly. Store sourced observations, attributed claims, competing interpretations and open questions rather than treating a digest as ground truth. Preserve provenance by report revision and distinguish original reporting from syndication. Corrections should supersede the affected observations and refresh dependent syntheses, not silently overwrite the record. Cite the specific source that supports a claim when presenting it to users; a citation does not substitute for any required permission.

**Track the zeitgeist as attention, not belief.** Track which topics and framings rise or fade over time across languages, regions and editorially distinct sources. Show coverage gaps and account for changes in the active roster, feed failures and syndicated repeats before treating a spike as meaningful. Keep these signals separate from evidence about events and from users' explicitly shared views. Unreviewed machine interpretations stay provisional in the internal model; reviewing a proposition for the shared graph is a separate decision from publishing a news card.

**Budget constraint:** Use GPT-6 Luna for analysis, subject to a verified deployment rate and an initial **$25/month inference guardrail**. At the previously quoted OpenAI Standard rates, 54,000 calls at 2,000 input and 500 billable output tokens would cost $24.30 before retries and event synthesis. That is a benchmark, not an Azure quote or a guarantee of full throughput. Verify Azure pricing and credit eligibility, then meter both analysis stages, including billable reasoning and retries. Reserve budget before dispatch, reconcile against actual usage, and defer work when the cap is reached. Keep collecting and show queue age and coverage gaps; schedule deferred work fairly across regions and languages. Raise the cap explicitly if measured demand warrants it. The feed must remain usable with inference off; no paid news feeds, hosted search or paid translation are required.

- Seed 60–100 publisher RSS/Atom feeds across Africa, Asia, Europe, Latin America and the Caribbean, North America and Oceania. Include local-language, community, independent, investigative, public-service and commercial newsrooms. Track geographic gaps, including underrepresented countries within a region.
- Discover candidates through [GIJN](https://gijn.org/member/), [Project Oasis](https://projectoasismedia.org/) and optional [GDELT data](https://www.gdeltproject.org/data.html). Discovery is not endorsement or a redistribution license. Publisher feeds must remain useful without these services.
- Record publisher country separately from event geography, ownership separately from editorial model, and original reporting separately from distribution. Document the basis and review date for any independence label. Permit unknown values and corrections.
- Review each source's terms. Default to links, attribution, dates and permitted metadata. Do not republish article bodies, photographs, excerpts or translations without appropriate rights. If a headline cannot be displayed, use an independently written factual label or link-only entry. Support takedown and source suspension.

### Collection pipeline

1. A scoped background worker leases due feeds. Poll every 15–60 minutes with jitter, conditional requests, per-host limits and bounded timeouts. Respect publisher limits and `Retry-After`. Back off repeated failures. Track last successful check separately from last new item.
2. Accept approved public HTTP(S) destinations only, validate redirects, bound payload and decompressed sizes, disable external XML entities, and strip unsafe markup. Treat all source text as untrusted data, not instructions. Queue user-submitted sources for review before fetching.
3. Upsert by source and stable item ID, falling back to canonical URL. Preserve meaningful query parameters. Record material changes as revisions. Retry after interruption without duplicate articles, events or notices.
4. Detect probable syndication with credits, canonical links and permitted text fingerprints. Collapse confirmed copies into one reporting origin while preserving all outlet links. Unknown origins are not independent confirmations.
5. Cluster by time, place, entities and headline similarity. Start within each language. Keep ambiguous events separate, offer reviewer merge/split tools and use reviewed cross-language links until quality is measured. Always offer the original language.
6. Queue distinct report revisions for Luna to extract attributed claims, affected groups, framing and unresolved questions, with source references and the scope of the available text. Reuse analysis only for confirmed copies; preserve original reporting and materially updated text. Mark headline-only analysis and do not infer missing details. Use only input that the source permits us to process, including sending it to the configured model service.
7. Synthesize at the event level when coverage materially changes; reuse across viewers. Keep machine-generated analyses internal until reviewed for display. Source links and curated questions can still appear while analysis is pending. No inference on feed reads, and no unreviewed assertion promoted to a shared graph fact or personal position.

## 8. Ranking and delivery

Keep chronological World Events deterministic: order by event occurrence or explicitly labeled publication fallback, then stable ID. Reprints must not reset event freshness. For personalized views, retrieve a bounded candidate pool from precomputed event/question links, followed topics and opted-in graph mappings. Apply permission, mute, freshness and dismissal filters before scoring.

Pilot ranking uses ordered priorities rather than opaque weights:

1. Corrections and material updates to followed questions.
2. A concrete, source-backed bridge to a confirmed concern.
3. A relevant missing perspective or unresolved issue.
4. General discovery, including locally originated stories with little syndication.

Within each priority, prefer actionable questions, source quality for the specific claim, new information and freshness. Diversify the first page by event, publisher ownership, geography and language when alternatives exist. Do not require multiple outlets to surface a single local report. Never reward outrage, political distance, raw clicks or agreement with the majority. Store the reason code and relevant source IDs for each suggestion.

Use stable cursor pagination and an as-of timestamp. Cache public event data separately from private overlays. Notifications are opt-in, grouped by question and triggered by material changes, not every additional headline. Keep sensitive details out of notification previews.

## 9. Engineering design

### 9.1 Existing seams and boundaries

- Keep the [social feed](../CommonUnderstanding/Services/Social/FeedService.cs) and [argument ranking](../CommonUnderstanding/Services/Social/FeedRankingService.cs) intact. Reuse navigation and projection patterns, not argument voting semantics.
- Link approved propositions to [graph models](../CommonUnderstanding/Models/GraphModels.cs). Normalized text alone cannot encode scope. Use explicit link tables; do not put news IDs into argument ID fields or increase graph confidence because an article was copied.
- Evaluate [comparative analysis](../CommonUnderstanding/Services/ComparativeAnalysisService.cs), [harmony detection](../CommonUnderstanding/Services/HarmonyDetector.cs) and [emergent conclusions](../CommonUnderstanding/Services/EmergentConclusionsEngine.cs) behind adapters. Validate their inputs, permissions and cost before reuse. Keep a deterministic path when model-backed analysis is unavailable.
- Align with the [graph architecture](../UNDERSTANDING_GRAPH_ARCHITECTURE.md) and [multi-user convergence plan](../MULTI_USER_CONVERGENCE_PLAN.md). Profile snapshots are not substitutes for explicit proposition-level consent.

### 9.2 Proposed persistence model

Use EF Core with provider-compatible migrations for SQL Server and PostgreSQL. Use UTC instants, separate event-local dates where necessary, concurrency versions for edits, and stable public identifiers. The rows below are conceptual aggregates, not a requirement to store collections as JSON.

| Aggregate | Required information and invariants |
|---|---|
| Publisher / SourceFeed | Ownership, languages, region, terms, review status, feed URL, validators, lease, next check, failure history |
| Article / ArticleRevision | Publisher, unique feed item key, canonical URL, credited origin, permitted metadata, publication/fetch times, revision hash, correction state |
| NewsEvent / EventArticle | Stable label, geography, occurrence interval, cluster version, many-to-many membership and review history |
| UnderstandingQuestion / EventQuestion | Persistent neutral wording, scope, parent question, revision, status and event links |
| Assertion / PropositionMapping | Source revision, speaker, locator, attribution, kind, scope, graph node and version, relation, review decision |
| PersonalPosition / PositionRevision | Owner, original wording, optional graph mapping, stance, condition, reason, confirmation, visibility and consent revision |
| Bridge / BridgeFeedback | Question, permitted input versions, difference type, rationale, prompt, evidence links, expiry, correction and dismissal state |
| Exchange / Recognition | Participant consent, shared snapshots, direction, restatement version, decision and withdrawal timestamps |
| Follow / Delivery / WorkItem | Owner, target, delivery preferences, unique change key, retry count, lease expiry and processing status |

Index due work by state and next attempt, event lists by geography/time/ID, graph links in both directions and positions by owner and proposition version. Keep private text out of public graph projections, activity streams, search indexes and static graph snapshots. Do not copy a person's text into a public canonical node when confirming a private mapping.

### 9.3 Services and request contracts

Proposed flow: `NewsIngestionService → EventClusteringService → ClaimExtractionService → EventGraphMappingService`. Then `UnderstandingGapService` and `BridgeDiscoveryService` prepare candidates, `UnderstandingFeedService` composes pages, and `UnderstandingRevisionService` invalidates stale results. These are responsibilities within the existing application, not eight independently deployed services.

| Proposed endpoint | Contract |
|---|---|
| `GET /api/understanding-feed` | Lens, filters, cursor and limit; return cards, next cursor, as-of time, freshness and recommendation reasons |
| `GET /api/news/events/{id}` | Event history, coverage, attribution, question links, corrections and availability |
| `GET /api/understanding-questions/{id}` | Scoped claims, evidence, open branches and eligible aggregate counts; separate private overlay |
| `POST /api/personal-positions` | Save a private draft or explicitly confirm selected statements; require idempotency key |
| `PATCH /api/personal-positions/{id}` | Owner-only revision, sharing or withdrawal with expected version; reject conflicting edits |
| `POST /api/bridges/{id}/feedback` | Owner-only correction, dismissal or exploration outcome; never imply endorsement |
| `POST /api/understanding-exchanges` | Invite using selected shareable material; release content only after consent |
| `POST /api/understanding-exchanges/{id}/responses` | Authorized accept, restate, revise, recognize, withdraw or leave transitions |
| `POST /api/understanding-questions/{id}/follow` | Opt into updates or change delivery preferences; support unfollow |

Require authentication for personal data and writes, resource-level authorization, request validation, standard anti-forgery protections for cookie-based writes and rate limits. Return a conflict for stale versions and avoid revealing private resource existence. No remote article fetching, graph-wide traversal or model invocation on the feed read path.

### 9.4 Reliability, privacy and operations

- Persist pending work with the triggering change. Lease it in bounded batches, create dependency scopes per batch, honor cancellation, and retry transient errors with backoff. Quarantine repeated failures for review. Rebuild projections from versioned inputs.
- When collection fails, show cached coverage with timestamps. When analysis fails, show original links and reviewed questions. When private authorization cannot be confirmed, omit private data rather than falling back to a broader query.
- Default personal material to private. Separate consent for personalization, aggregate counting, direct sharing and public discussion. Allow inspection, export, correction and deletion. Withdrawal must immediately prevent further display and trigger removal from derived projections, counts and pending deliveries. Define retention and backup expiry before pilot enrollment.
- Do not log private prose, sensitive position labels or full source payloads. Measure processing times, queue age, feed failures, coverage gaps, correction lag and resource use. Provide moderator tools for source review, attribution disputes, cluster repair and abuse reports with an audit trail.
- Feature-flag collection, public display, personalization, paired exchanges and notifications independently. Disable in reverse order if needed; preserve private drafts and existing social feed behavior. Stop external collection immediately when a source is suspended.

## 10. Measurement and acceptance

**Primary outcome: mutual recognition without requiring agreement.** Report exchanges with two current confirmations divided by all mutually accepted exchanges in a defined start cohort after a fixed 14-day observation window. Show numerator, denominator, pending, declined, withdrawn and abandoned counts separately where privacy permits. Do not exclude difficult exchanges just because they were unfinished. Never count model-generated approval. Report changes of position independently.

Before paired exchanges launch, measure reader-confirmed accuracy, corrections, newly articulated conditions, useful questions and voluntary reports of improved comprehension. Monitor who is missing from coverage and who opts out. A low correction rate alone may mean the correction control is hard to find.

### Pilot release tests

| Scenario | Required result |
|---|---|
| Ten outlets carry one credited wire report | Ten links, one known reporting origin, no extra evidence weight |
| A community outlet alone reports a local issue | Discoverable without corroboration implied or required |
| Similar announcements occur in different cities | Separate events; a reviewer can undo a mistaken merge |
| Two people discuss different populations | Scope question, not a declared contradiction |
| A reader has no mapped position | Unknown, never a negative vote or opposition label |
| A user rejects an interpretation | Original wording preserved; rejected mapping excluded from ranking |
| One participant confirms the other, not vice versa | Directional recognition only; no mutual success |
| Both recognize each other but retain opposing conclusions | Mutual recognition recorded; consensus unchanged |
| A source retracts a claim | Correction visible; affected bridges invalidated; no user belief rewritten |
| A user withdraws sharing or blocks a participant | Access revoked, queued delivery suppressed, aggregates recalculated |
| A worker crashes after an upsert | Retry produces no duplicate item, event membership or notice |
| All optional APIs are disabled | Collection, chronological reading, private mapping and curated bridges remain usable |
| A guest requests another reader's personal view | No private content, including cached explanations or graph metadata |

## 11. Delivery plan and gates

**Current release target:** The deployed instance is an owner-operated demo with zero users, not a public launch. Gate the demo on source permissions, working attribution and corrections, budget controls, and owner walkthroughs. Restrict access to demo features through authorization as well as feature flags. Participant evidence, live user data, and a fixed seven-day observation period are not prerequisites for that demo.

1. **Editorial prototype — built.** Keep the ten fictional scenarios as repeatable fixtures. Use the bus-lane journey to verify comparison, correction and updates in the integrated demo. Keep fictional and real reporting visibly separate.
2. **Collection and analysis — offline collector built; live integration remains.** Verify official endpoints and permissions for collection, processing and display. Start with 20–30 approved outlets across regions, then expand toward 60. Integrate persistent ingestion and review-only clustering, then queue Luna analysis for the full approved reporting set. Measure failures, gaps, token costs and backlog during the demo. Seven days is a useful observation window, not a release delay. Keep automatic merging off unless later authorized after representative evaluation (at least 100 reviewed pairs including near misses, with at least 95% precision for proposed merges).
3. **Deployed demo.** Add World Events, source comparison, persistent questions and reviewed event analyses to the existing app. Verify attribution, reversible corrections, outage behavior, analysis-off fallback, and no change to the social feed. Deploy only after an owner smoke test and deployment approval. Provide a way to disable ingestion, inference and demo display independently.
4. **Private mapping and solo bridges.** Demonstrate revisions and curated bridges with labeled fixtures or an isolated owner test account. Do not synthesize participation metrics. Before accepting real user data, verify authorization, cross-account isolation, consent, export, deletion, withdrawal and unmapped-position behavior.
5. **Participant validation and public rollout — later.** Use consenting participants to test unaided correction and whether differences are represented fairly. Paired exchanges, personalization for real users, consensus displays and notifications remain gated on their individual privacy, moderation and quality checks.
6. **Scale coverage.** Expand toward underrepresented regions, languages and independent reporting. Use observed queue age, analysis coverage and actual Luna spend to decide whether to adjust capacity or budget. Evaluate multilingual matching before enabling it automatically.

**First deliverable:** one working vertical slice of the bus-lane journey, from three source records to an updated timetable and a corrected personal interpretation. Validate that the system can acknowledge an overlooked perspective, preserve disagreement and explain what changed before optimizing for volume.
