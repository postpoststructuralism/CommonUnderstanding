# Understanding Feed delivery plan — 2026-12-27

## Outcome

A signed-in reader sees a changing, concise edition rather than the same five manually selected stories. Each item has a stable route, attribution, and an honest account of the available analysis. A reader can examine claims, compare sources, follow verified graph connections and reflect on a difference without being assigned a belief. An unpublished report can still inform the internal event map. The owner can see which step limits coverage.

Baseline: the [specification](2026-12-25_understanding-feed-spec.md) describes the product; the [runbook](2026-12-25_understanding-feed-collection.md) describes the hosted worker and permissions. At planning time 32 feeds had returned 762 reports, but only five story cards were visible. Polling more feeds alone cannot fix that.

## Sequencing, ownership and acceptance

| Work | Model and cost rationale | Dependency | Acceptance evidence |
|---|---|---|---|
| 1. Define source rights and publication boundaries | Astra — high consequence decisions about eligibility, provenance and consent | Existing roster | Separate metadata, analysis and display permissions. Unknown and revoked permissions fail closed. Never auto-publish model drafts. |
| 2. Expand sources in batches | Luna — repetitive endpoint and terms checks; Astra adjudicates exceptions | 1 | 60 distinct, working publishers across six regions, including local and independent news. Count only successful hosted fetches, not duplicate feeds. Record blocked, ambiguous and regional gaps. |
| 3. Continuous edition | Sol — bounded data transformation and regression tests | 1 | Include recent, attributable links from explicitly display-cleared publishers without requiring AI. Reserve room for reviewed stories, deduplicate and diversify sources. Never expose private metadata. New eligible input changes the next edition without a code release. |
| 4. Digestion and evolving events | Astra — align claims and evidence without implying corroboration; Luna — metered structured extraction | 1; parallel to 3 | Prefer cleared substantive input, preserve exact revision citations, group only verified memberships, account for corrections, repeated coverage and incomplete observation windows. Process under one $25 UTC-month ledger and show deferred work. |
| 5. Reader experience | Sol — MVC and accessible interactions | 3 and existing detail contract | Distinguish source-only from analyzed stories. Use existing graph pages. Allow private, correctable, scoped comparison with a reported claim. Unknown is not dissent. No profile updates from reading. |
| 6. Operations | Luna — focused validation; Astra — metric semantics | 3–4 | Monitor actual coverage, substantive versus headline scope, editorial state, evidence of synthesis and cost without leaking unapproved text. Distinguish reporting attention from population sentiment. |
| 7. Release and verification | Astra — coordinate scoped build, deploy and rollback | 2–6 independently releasable | Test new arrivals, mixed permissions, duplicates, withdrawals, budget behavior, privacy and guest protection. Verify hosted worker results, edition counts and health. Retain previous package and reviews; roll back code independently of the billable ledger. |

## Release evidence — 27 December

- The deployed [edition](https://common-understanding-v2.azurewebsites.net/world-events) exported 63 cards from 64 reports: eight reviewed stories, including a two-report ONS event, and 55 attributed source links. Six stories contain scoped, reviewed AI summaries and propositions. Browser-only comparison and search are shipped. The operator monitor shows synthesis, sample windows, AI budget and source health.
- The [monitor](https://common-understanding-v2.azurewebsites.net/world-events/monitor) recorded 762 reports from 32 direct feeds. A separate three-hour GDELT discovery sample recorded 652 references from 74 curated reporting domains across six regions. No article text was acquired through this channel. The direct-source target is **not** satisfied by these domains. More publishers still need working endpoints and applicable permissions.
- Forty-seven worker tests and 15 isolated application tests passed, followed by two additional personal-map tests. The hosted worker refreshed successfully and guest access was challenged. The owner should verify the final signed-in layout. ONS economic abstract ingestion was tested with simulated feeds; live eligibility depends on the next due content refresh. The existing per-revision permissions still apply elsewhere.
- Reflections remain temporary by default. After confirmation, the reader can explicitly save the position, conditions and bridge to an account-scoped private map. Each entry preserves the original proposition and any verified graph connection. Changed stories are historical rather than automatically remapped. Readers can revisit, export and delete entries; no saved position changes the public graph or enters Luna's input.

## Operating rules

- Keep acquisition, inference and reader display separate. A rights decision must reference the official policy and limit the use to the permitted content. A feed that works locally but fails on Azure is not active.
- Reuse the existing WebJob, SQLite ledger, reviewed snapshot and ASP.NET routes. Do not change social argument semantics. Keep private drafts and unverified graph associations out of the reader edition. Do not add paid services or lift the inference ceiling.
- Keep the current edition available through feed or model outages. Hold automatic merging pending the evaluation in the specification. Do not turn source diversity or attention into evidence of agreement.
- Validate each workstream against the acceptance criteria, not the number of files changed. Track live outcomes separately from code-only delivery and disclose any remaining gaps.
# Coverage benchmark

Measure unique article URLs visible to readers in a rolling 24-hour window, not collected rows, homepage links, or repeats. Use 500 visible articles in 24 hours as the first volume milestone and 2,000 as the next; track daily volume, publisher diversity and freshness separately from editorial story counts. [Ground News](https://ground.news/about) reports processing nearly 60,000 articles daily, not displaying that many as separate stories. Its input volume is a scale reference, not a measured display count. A source must clear automated headline display before counting toward the target. Increasing snapshot capacity alone does not reach either milestone.

## Executive briefing implementation — 2026-12-29

The signed-in World Events landing route is the briefing; the article list remains at `/world-events/articles`.

The signed-in `/world-events` route now defaults to the briefing; `/world-events/articles` keeps the full searchable list, and legacy `?q=` and `?p=` URLs continue to show the list. The briefing selects up to five current reviewed developments and shows source links, uncertainty, reasoning dependencies, and private guided reflection. Interests and expertise are optional account-private preferences and stay out of worker prompts. Indexed links and attention signals are explicitly distinguished from verified developments.

The scheduled worker adds comparable-window trend and coverage audit fields, plus up to 100 private claim-to-passage matches. Matches are editorial review leads, not truth verdicts. Luna remains within the existing $25 worker cap, source allowlist, exact revision permissions, and human publication review. It is not an independent fact-check engine, and the curated seven-day major-event reference set is not yet complete. The reader uses the evidence that exists and says when there is none; it does not synthesize unreviewed links into facts. No schema migration, new provider, or page-load model call.
