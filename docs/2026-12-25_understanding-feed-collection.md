# Understanding Feed: collection pilot runbook

**2026-12-27 — Live service and separate local fixtures.** See the [delivery plan](2026-12-27_understanding-feed-delivery-plan.md) for roles and acceptance criteria. The [editorial pilot](2026-12-25_understanding-feed-pilot.md) uses fictional reports; it does not modify the live edition.

## Private perspectives

The `/world-events/mine` view is scoped to the signed-in account. Confirming on a story is temporary; a separate save action appends a private entry to the existing journal store in a dedicated scope. Saves validate the selected proposition against the current edition and reject stale versions. The personal map preserves previously saved positions and exposes export and per-entry deletion. The source-linked proposition may point to a reviewed collective node; this is not consensus or an inferred endorsement. No feedback or personal positions are included in the collector, shared graph or model prompts.

## Current publication policy

The hosted worker builds a signed-in edition every 15 minutes. Reviewed stories take priority. The remaining space, up to 100 stories and 1 MiB total, rotates among eligible source links by freshness band, suppressing duplicate URLs and titles. `edition.py` checks both the current roster and explicit feed, source URL and rights rules. Only pinned Federal Reserve, SciDev.Net, GOV.UK and dated ONS paths qualify. This is permission to show attributed links, not to publish unreviewed analysis. `review.py revoke KEY` retains a null suppression marker. Keep the key to suppress automatic fallback across corrections. To roll back, restore the previous WebJob package and run it against the current ledger; do not restore an older spend ledger.

The optional `gdelt-enabled` marker beside the hosted ledger enables three-hour sampling of [GDELT](https://blog.gdeltproject.org/data-tools/) English and translated GKG indexes. Only curated domains, query-stripped URLs, supplied themes and index times are stored in a separate rolling seven-day table. These references are not fetched from the publisher, displayed on the reader feed or sent to Luna. The operator sees domain totals by region, separately from direct feeds. They are not a poll, proof of readership, or a direct-source count. Remove the marker to stop sampling.

The ONS `ons-ogl-economic-abstracts` policy permits the worker to use already-released, first-party economic descriptions from the exact ONS calendar RSS endpoint under the [ONS terms](https://www.ons.gov.uk/help/termsandconditions). The adapter limits eligible release families and rejects credited, suspect or undated entries. These are short publisher descriptions, not full articles. The input is tied to its revision, expires after 30 days, and remains internal. Manual excerpts override it. Removing the policy stops automatic eligibility. Other sources still require explicit permissions. Never claim the tool has read an article from its headline alone.

## Run without contacting a publisher

### Full local walkthrough

From the repository root, run `node .\prototypes\UnderstandingFeedCollection\demo.cjs` and open [World Events](http://127.0.0.1:4174/). It starts with a fresh temporary fixture database, runs collection and simulated analysis, then serves the resulting snapshot. One report is marked with a simulated review so you can compare it with a source-only card. The **fictional perspectives and bridge exercises** link opens the editorial workflow, where you can correct a private interpretation and revisit it after a follow-up event. Stop the demo with Ctrl+C when finished.

This walkthrough does not contact publishers, call GPT-6 Luna, spend Azure credits, or change the deployed app. Fixture reports are not real news; private reflections stay in the browser tab. The fixture walkthrough does not replace publisher permissions or Azure pricing verification.

### Inspect collection and pair review directly

From the repository root in PowerShell, create a fresh working directory outside the repository. Keep the same directory for repeat runs of the same dataset.

```powershell
$pilot = '.\prototypes\UnderstandingFeedCollection'
$work = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
$db = Join-Path $work.FullName 'fixture.sqlite'
$pairs = Join-Path $work.FullName 'pairs.csv'
python -B "$pilot\collector.py" --once --catalog "$pilot\fixtures\catalog.csv" --db $db --pairs $pairs
python -B "$pilot\report.py" --db $db --pairs $pairs
python -B "$pilot\test_collection.py"
```

Expect two fictional sources, four source items, and no reviewed precision until decisions exist. Replaying the collector should add zero items. Inspect the pairs: the same Luma Junction bus proposal appears twice, but Bay Point is another place and market hours are a different issue. Mark `same` or `different` in the decision column only; leave uncertain pairs blank. Save as UTF-8 CSV and rerun the report. Never count these examples toward live validation. Do not combine pair files or databases from different runs.

To exercise the analysis review gate on this same fixture database, run `python -B "$pilot\analysis.py" --db $db --fixture`. Use a revision ID from `status.currentRevisions` with `--review <id>` to inspect its draft and `--approve <id>` to approve that revision. A material correction requires a new approval. Run `python -B "$pilot\test_analysis.py"` for queue and visibility checks.

## Publisher review before any live request

### Restricted Azure demo handoff

The owner approved a headlines-only seed from [GOV.UK](https://www.gov.uk/search/news-and-communications.atom) and eligible [Reserve Bank of Australia releases](https://www.rba.gov.au/rss/rss-cb-media-releases.xml). These are primary sources, not independent journalism. Check each item's scope against [GOV.UK reuse rules](https://www.gov.uk/help/reuse-govuk-content) and [RBA copyright terms](https://www.rba.gov.au/copyright/). Exclude third-party and other restricted material, and record the required credit and licence before displaying an item. Neither source is cleared here for hosted inference. Keep the main candidate shortlist pending.

The 2026-12-26 seed pass collected 20 GOV.UK entries. A subsequent pass retrieved 15 Global Voices and 10 360info entries under their published reuse terms, with item-level checks before display. The [restricted App Service demo](https://common-understanding-v2.azurewebsites.net/world-events) was updated with five reviewed cards across the three outlets. RBA returned HTTP 403 and remains pending. No automatic publishing or inference is enabled.

Collection now runs on Azure App Service as the `world-events` WebJob. It checks the roster every 15 minutes; each outlet is due no more often than its configured three-hour interval, subject to backoff. The old Windows task is disabled. The authoritative ledger and reviews are under `/home/data/world-events-worker`; local copies are cutover backups, not live review inputs. Review changes must reach the hosted reviews file before the next edition. New items stay private until their exact revisions are approved.

### Hosted worker and rollback

`package-webjob.ps1 -Output <new ZIP path>` builds a code-only Linux WebJob package. It checks every 15 minutes, takes a single-writer lock, polls due approved sources, optionally queues cleared revisions for Luna, and atomically exports current human-approved reviews. The package contains no roster, ledger, review data or credentials. The checkout is not a substitute for a backup.

The Linux runtime check and a real hosted cycle succeeded on Python 3.11 with SQLite JSON support after the approved [Linux WebJobs setup](https://learn.microsoft.com/en-us/azure/app-service/quickstart-webjobs). All three approved feeds returned HTTP 304 on the manual verification run. The first automatic run (`202612261730000640`) also succeeded and refreshed the five-card edition without inference. The `enabled` marker in the private worker folder controls collection; without it the job only checks runtime compatibility.

1. Verify capacity, backup the active edition, and confirm authenticated access. Disable the Windows task and wait for any in-flight collection or inference to finish before copying the ledger. Use `backup_ledger.py --source <live SQLite> --target <new backup SQLite>`; it refuses overwrites and verifies the integrity of the copy.
2. Place the verified ledger as `live.sqlite`, the approved `owner-seed.csv` and `seed-reviews.json` in `/home/data/world-events-worker` with access limited to the operator and worker. Do not put these files or a model key in either ZIP or the web root. Leave Luna settings absent until rates, the model and processing permissions are verified.
3. Run the job manually first, confirm valid output at `/home/data/world-events-seed.json`, and verify owner access and guest protection. Then verify a scheduled run without any workstation process. Keep the prior edition for rollback. To revert, stop the hosted worker before resuming Windows; if hosted inference ever ran, transfer and verify the newest ledger first so prior charges cannot be forgotten.

### Review and publish an edition

Run review commands against the hosted ledger and reviews on the authorized host. The commands below illustrate the equivalent workstation workflow for a local trial or rollback; after cutover, do not use the workstation's old reviews or `publish-owner.ps1 -Apply` to replace the hosted edition. The hosted worker exports its own reviews on the next run. Do not copy draft text into an edition before checking its claims against the source and marking its scope. Use explicit human grouping only; leave unrelated or uncertain matches separate.

```powershell
$w = Join-Path $env:LOCALAPPDATA 'CommonUnderstanding\WorldEvents'
$reviewArgs = @('--db', (Join-Path $w 'live.sqlite'), '--catalog', '.\owner-seed.csv', '--reviews', (Join-Path $w 'seed-reviews.json'))
python -B .\review.py @reviewArgs list
$key = 'replace-with-an-exact-key-from-list'
python -B .\review.py @reviewArgs draft $key
# Approve with the exact key, credit, licence URL and reviewed text, or revoke that key.
python -B .\review.py @reviewArgs approve --help
.\publish-owner.ps1         # Build and inspect an edition locally
.\publish-owner.ps1 -Apply  # Upload only the reviewed snapshot, no code deployment
```

Optional `--event-key` and `--event-title` attach multiple independently reviewed reports to one event. The exporter rejects conflicting group labels or conflicting editorial text. Corrections invalidate old revision approvals automatically. Re-export and publish after a withdrawal to remove the card from the deployed edition; local review changes do not publish automatically.

Signed-in users can open **World Events** from the main navigation or the conversation header. The compact list links to a separate story page with sources, reviewed AI summary, logical breakdown, and links to existing graph node pages. The owner-only **Monitor collection and review** link shows the latest export's aggregate backlog, AI clearance and feed health without exposing drafts. It does not approve reports or predict publication dates. The app uses `WorldEvents__OwnerAccountId` only for monitoring, not for story access.

To add analysis, pass `--reviewed-ai-summary` (label the model and input scope) and `--propositions-file` to `review.py approve`. The JSON array contains `text`, `kind` (`Claim`, `Evidence`, `Assumption` or `Conclusion`), optional `dependsOn` (one-based positions of earlier propositions from that report), and optionally a verified `graphNodeId` with a `mappingReason`. The exporter attaches source numbers. A thematic connection is not equivalence, verification, or consensus. Leave unmatched propositions unmapped. The National River Walks card is the first reviewed example; other stories can show an explicit unavailable state.

The scheduled collection script can also run Luna and rebuild a local edition. To enable inference, the private working directory needs `luna-settings.json` with `enabled: true`, `endpoint`, `deployment`, `inputRate`, `outputRate`, `inputTokenCeiling`, `pricingReference`, and `sourceIds`. Rates must be verified Azure USD-per-million-token rates (use strings), and the task must receive `AZURE_OPENAI_API_KEY` through its private environment, never through JSON or task arguments. The file `luna-permissions.json` must contain an array of exact `item:revision:hash` keys cleared for hosted AI. Collection approval never substitutes for this. The runner checks the current roster and edition revisions; a correction or source withdrawal can prevent dispatch. The deployed owner edition remains independent of Luna and only changes through reviewed export and explicit upload.

The ASP.NET `/world-events` route stays off by default. To turn it on, set `WorldEvents__SnapshotPath` to an absolute operator-managed path outside the public web root and set `WorldEvents__Enabled=true`. All signed-in application accounts can view the reviewed edition; anonymous visitors are challenged. Drafts, approvals, the ledger and publishing controls are not served by this route.

On 2026-12-26, SciDev.Net became the fourth collecting outlet (20 reports on the first hosted poll). It is cleared for headline collection, not hosted inference. Three individually cleared GOV.UK headline revisions completed GPT-6 Luna analysis on the same day. Azure Retail Prices API listed East US Global Standard short-context meters at USD 0.10 input and 0.50 output per million tokens. The runner reserves and reconciles conservatively at the higher published long-context rates, USD 0.20 and 0.75, with the documented 922,000 input-token ceiling. The three drafts are private; the conservative ledger recorded USD 0.0005682, not an invoice or confirmation of credit coverage. Additional revisions require separate clearance before dispatch.

`export_demo.py --db <live SQLite path> --catalog <approved CSV> --reviews <private JSON> --output <private snapshot path>` exports only current, explicitly cleared items from approved sources. The review object uses `itemId:revision:revisionHash` keys. Each entry requires `credit` and an HTTPS `licenseUrl`, with optional `reviewedQuestion` and `reviewedSummary` for editorial text. Use the current IDs and hashes from `pilot_items`. Omit items whose required content or attribution cannot be displayed. Regenerate the snapshot after a correction or withdrawal; keep it out of static assets and the release ZIP. The demo shows curated cards, not automatically merged events or raw model output.

`luna.py` is a separate operator-runner; keep it off until the exact Azure deployment, rates, billing bounds, credits, and source-processing permissions are verified. It requires explicitly allowlisted source IDs and reserves the maximum token charge in a persistent SQLite ledger before each call. The $25 UTC-month guardrail covers this runner, not other clients or the Azure invoice. Drafts stay private until separately reviewed.

[The candidate list](../prototypes/UnderstandingFeedCollection/candidates.csv) is a starting list, not a verified directory. All 60 entries are pending. Region describes the publisher, not the event. Language, ownership, classification and endpoint availability require verification. Replace unavailable outlets while preserving the six-region balance, local-language representation and a mix of independent, community, public and mainstream reporting. Do not assume an outlet is independent based on its name.

### First source review batch (2026-12-26)

The latest batch added The Public Domain Review's Collections section (66 entries; essays, blogs and media excluded) and the National Hurricane Center's Atlantic outlook feed (one entry). Both are private metadata only. The latest successful hosted snapshot shows **32 collecting sources and 762 reports**. No items from either source were published or sent to Luna.

The European Medicines Agency joined for private metadata and added 16 entries. Subsequent Azure checks verified Our World in Data (10 reports) and European Digital Rights (20 reports), both private metadata only. The current hosted totals are **30 collecting sources and 695 reports**. None of this material was sent to Luna or published. Keep the European Centre for Disease Prevention and Control and Eurofound endpoints pending: both returned HTTP 429 during the endpoint check. Do not count locally reachable but unverified feeds toward the live target.

The next Azure batches added the Brazil Ministry of Environment and Climate Change (seven Portuguese news entries after excluding attachments), NIST (40), the Electronic Frontier Foundation (50), Creative Commons (10), the World Wide Web Consortium (25), Debian Project News (7), the U.S. Bureau of Economic Analysis (52), nonprofit magazine Reasons to be Cheerful (10), The Document Foundation (10), Kubernetes Blog (50), Rust Blog (10), and The Go Blog (10), all for private metadata only. The hosted runs succeeded; the latest snapshot shows **27 collecting sources and 649 reports**. Nothing from those batches was published or sent to Luna. These technology feeds expand subject coverage but do not replace independent general-news reporting or fill geographic gaps by themselves.

The [follow-up rights audit](../prototypes/UnderstandingFeedCollection/candidate-rights-audit.csv) covers all 35 parseable shortlist entries. No new unconditional clearance was found in those entries: several publishers explicitly exclude automated extraction or organizational use, and elDiario.es requires a noncommercial-use decision and item-level exclusions. Replacement feeds verified on Azure: Welsh Government (100 entries), Africa Is a Country (20), and New Zealand Department of Conservation (37). The latter two license original material under CC BY 4.0; all three are enrolled as `private-metadata-only`. Two locally working replacements did not work from Azure: FDA redirected to an abuse-detection page, and Australian Prime Minister media releases returned 403. Both remain pending rather than bypassing those controls. The latest healthy run showed 15 collecting sources and 368 reports.

Review sources for **internal discovery and analysis separately from story-card display**. A source with suitable processing terms can contribute attributed observations without its headlines or summaries being republished. The hosted Luna runner can use an operator-cleared excerpt or paraphrase (up to 6,000 characters) from a private `luna-excerpts.json` keyed by `item:revision:hash`, with `text`, `permission`, and an ISO UTC `expiresAt` value. Keep the separate `luna-permissions.json` entry. Do not include personal data or uncleared third-party text; remove expired input from the manifest and backups under the agreed retention policy. The worker excludes expired, changed, or withdrawn excerpts from the current projection and deletes expired derived digests on enabled inference runs. No automatic article fetching is enabled.

For individually cleared GOV.UK releases, the worker can now retrieve text from the official Content API instead of relying on a manually supplied excerpt. The private `luna-govuk-releases.json` maps exact `item:revision:hash` keys to SHA-256 fingerprints of the approved extracted text. A matching general Luna clearance is also required. Only canonical GOV.UK news URLs are accepted. The adapter strips quoted and embedded material; review the actual extracted text for licence exclusions before recording its fingerprint. If the source text changes, the worker does not send it under the old clearance.

Run `digest.py --db <hosted ledger> --catalog <hosted roster>` from the authorized host to inspect current provisional observations and their citations. Add `--suggest-pairs` to surface close, recent substantive reports from different feeds for review. Suggestions are bounded and never create groups or imply corroboration. An optional private `luna-events.json` maps reviewed event keys to exact report revision keys. The digest groups those observations, preserving differing accounts and the source links for repeated claims. The owner monitor receives only aggregate counts. The live worker retrieved and digested the GOV.UK poultry-standard release through the Content API; the edition stayed at five cards. Broader publisher retrieval and automatic merging are not enabled.

The Azure worker also refreshes `internal-digest.json` beside the private ledger after each cycle. It contains current observations, any reviewed event syntheses, and suggested pairs. It is not a static asset and is not accessible from the signed-in story feed. Treat it as a snapshot: check `generatedAt` and the job status before using it, especially after a permissions change.

The first live multi-report synthesis grouped the ONS quarterly national accounts bulletin and its accompanying economic commentary for July to September 2026. Luna digested two individually cleared factual paraphrases; the private event retained five observations with provenance to both revisions. The publications use the same national accounts release and are not independent corroboration. Neither was added to the signed-in edition.

Agência Pública, Mongabay India, the European Central Bank's press feed, and The Conversation Africa are collecting headline metadata privately. Their catalog rows use `private-metadata-only`, which prevents publication and hosted AI even if a review or analysis allowlist is supplied. All four completed a live poll. The Conversation Africa shares an official feed for feed readers but prohibits systematic republication; its metadata-only enrollment does not clear article text, publication, or inference. Other publishers do not inherit this clearance.

The [60-URL endpoint audit](../prototypes/UnderstandingFeedCollection/candidate-endpoint-audit.csv) found 35 parseable feeds and 25 that failed the collector's strict availability check. This is an endpoint check, not a rights approval. The [active roster](../prototypes/UnderstandingFeedCollection/owner-seed.csv) also includes NASA, the Federal Reserve Board, the UK Office for National Statistics, and Wikimedia Diff for metadata collection. All four completed a hosted poll. Keep third-party material out of the reviewed edition; new sources are not enabled for hosted AI by enrollment.

Prioritize publisher-owned items from Agência Pública, Mongabay India and The Conversation Africa for the next batch. Their licenses and republication conditions differ; where original content and exceptions cannot be distinguished reliably, do not enroll the mixed feed yet. Keep noncommercial-only sources pending unless that limitation can be met. Do not count feed redirects or blocked sources as active.

The official endpoints below returned RSS or Atom during research. They are candidates or replacements toward the **60 active-source target**, not additional approved feeds. Confirm applicability to the demo and individual items before enrolling. None is cleared here for hosted AI.

| Outlet | Feed | Official policy and review note |
| --- | --- | --- |
| Global Voices | [RSS](https://globalvoices.org/feed/) | [Reuse](https://globalvoices.org/about/global-voices-attribution-policy/): CC BY 3.0 for original work unless noted; credit the author and exclude uncleared third-party media. |
| Agência Pública | [RSS](https://apublica.org/feed/) | [Republishing rules](https://apublica.org/republish-our-stories/): CC BY-ND 4.0 with specific headline and attribution rules. |
| Mongabay India | [RSS](https://india.mongabay.com/feed/) | [Reuse](https://news.mongabay.com/copyright/creative-commons/): CC BY-ND 4.0 and publication conditions; confirm the headline workflow. |
| The Conversation Africa | [Atom](https://theconversation.com/africa/articles.atom) | [Guidelines](https://theconversation.com/africa/republishing-guidelines): linked short extracts allowed; systematic republication restricted. |
| Dialogue Earth | [RSS](https://dialogue.earth/en/feed/) | [Policy](https://dialogue.earth/en/republishing/): noncommercial, no derivatives, with a two-day delay requested. |
| SciDev.Net | [RSS](https://www.scidev.net/global/rss.xml/?type=header) | [Feed guidance](https://www.scidev.net/webfeeds.html): expressly provides embeddable titles and blurbs; third-party material needs separate clearance. |
| Asia Pacific Report | [RSS](https://asiapacificreport.nz/feed/) | [About and license](https://asiapacificreport.nz/about/): differing noncommercial license notices; clarify before use. |
| 360info | [RSS](https://360info.org/feed/) | [Terms](https://360info.org/about-us/terms-of-use/): CC BY 4.0 for original work; author credit and a license link required. |
| openDemocracy | [RSS](https://www.opendemocracy.net/rss/) | [Syndication](https://www.opendemocracy.net/syndication/): check item license and obtain permission for regular or for-profit reuse. |
| FactCheck.org | [RSS](https://www.factcheck.org/feed/) | [Copyright policy](https://www.factcheck.org/copyright-policy/): attribution, source link and publisher notification for applicable material. |
| Voice of America | [RSS](https://www.voanews.com/api/) | [Copyright](https://www.voanews.com/p/5338.html): only original VOA material is public domain; filter out wire and other third-party material. |

1. Record the owner's decision for the restricted demo. With zero users, use an owner walkthrough; participant results are required later, before the public rollout, not before demo collection. Agree on storage location, budget, retention, removal handling and who will operate collection.
2. Make a private working copy of the CSV outside the repository. Confirm each outlet's official endpoint, editorial ownership and terms. Record evidence for permitted automated access, title, URL, timestamp and credit storage, derived comparisons, review exports and retention in the review log. Do not enroll link-only or restricted sources if this collector cannot satisfy their terms. Check applicable polling limits. Resolve redirects manually to the official HTTPS URL before approving it.
3. For each permitted row set `terms_url`, `reviewer` (reviewer ID), `reviewed_on` (ISO date), `interval_minutes` (normally 15–60, never faster than permitted) and finally `decision=approved`. Use stable unique IDs. Leave all unresolved sources pending. A completed row is an operator attestation, not automatic license validation.
4. Obtain live-run authorization for new sources. Build toward 20–30 reviewed outlets, then 60. For a new trial use a separate live database and pair file, never the fixture paths or a copy of a running ledger. Run `--once --live --catalog <reviewed CSV> --db <live SQLite path> --pairs <live CSV path>`; without `--live` only local fixture rows are eligible. Keep manual passes from overlapping the scheduled task and respect source rates. Use the first seven days as an observation window, not a waiting period. Stop the runner before editing its roster and keep all output private. The collector does not call Luna; verify processing permissions and enforce the inference budget separately.
5. Set a row back to `pending` to stop future enrollment, stop the runner for urgent removal and apply the agreed removal policy to stored data and exports. Disabling a row does not delete prior records. Record restarts and roster changes. Restart the observation window if the approved cohort changes materially.

## Monitoring and decision criteria

- Check each pass's eligible, attempted and failed counts. Due times, conditional requests, per-host limits and retry delays can reduce attempts. Failures require inspection; a quiet publisher may have a recent successful check but no new item. Review `pilot_checks` for individual status, `pilot_sources` for scheduling, `pilot_revisions` for changes and `pilot_syndication` for shared URLs/headlines. A match is a hint, not proof of shared origin.
- Run `report.py` against the live paths. Health covers rolling seven 24-hour windows, with lifetime item counts. A check in each window is not proof of seven full days of operation. Verify elapsed time, outages, actual successes, freshness by region/language, coverage gaps and the final approved roster independently. Retired sources may remain in health history.
- Candidate generation compares recent same-language headlines from different sources within three days. Token overlap is a screening heuristic, not semantic equivalence. Inspect places, dates, attribution and context manually. Sampling is bounded and biased toward similar headlines; include near misses and audit omitted matches separately, especially languages without word spaces. Blank is not a negative vote.
- Before reviewing, freeze a copy of the sample and threshold (default `0.8`). Review at least 100 distinct pairs including below-threshold cases. Precision is confirmed same-event pairs divided by all **reviewed above-or-at-threshold** pairs. Report numerator, denominator, false merges and missed matches. No denominator means unknown, not 100%. Do not select a threshold retrospectively on the evaluation sample.
- Keep review-only behavior unless the [release criteria](2026-12-25_understanding-feed-spec.md) are satisfied, including at least 95% precision and an explicit decision based on a representative sample. No automatic merge, public publication or production rollout is enabled by this utility, regardless of score.
