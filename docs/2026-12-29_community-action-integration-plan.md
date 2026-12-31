# Community Action: AnythingApp integration plan

**Date:** 2026-12-29 · **Status:** First slice and database tables deployed to the existing Azure instance; access uses the standard CU login.

**Current operating reality:** CU has one Azure development instance and no users. Build the working workflow first. Do not stand up environments, create test-account infrastructure, or repeat the same walkthrough locally and in Azure.

## 1. Recommendation

Launch **Community Action** as a secondary capability of **Common Understanding (CU)**, not as a separately financed product. CU remains the place to explore issues, evaluate evidence, and discuss what to do; the action board lets an invited community turn a discussion into a concrete request for help. Common Understanding owns the name, user relationship, roadmap, operating budget, support and success measures. “Community Action” is a working feature label, not a second brand.

- Build **a moderated request board** as a bounded `/community-action` module in the existing CU web deployment. Use CU's existing login, App Service, Azure SQL database and telemetry. The first implementation does not require another paid Azure resource, second sign-in, or migration of AnythingApp's database. Verify that additional load fits the existing funding; reuse is not the same as zero incremental cost.
- Keep AnythingApp as the source of workflow and UI patterns. Port only the request/response lifecycle into CU; do not import its entire application, Identity store, PostgreSQL/PostGIS migrations, hosted workers, legacy deployment targets, or live records. Defer marketplace, payments, transport and automated matching until there is a case for the next capability.
- Add a **Community Action** entry under Resources for signed-in users. Keep the homepage, feed and graph independent of action-board reads. Keep the module's routes and data access together; do not build an extraction layer now.

**Deployment alternatives:** A second App Service **site on the existing CU plan** remains an option if independent releases become necessary. It would still be a CU product and budget item, would share compute capacity, and would need a verified identity/data boundary and separate deployment operations. Hosting AnythingApp unchanged would still need PostgreSQL/PostGIS and its own login; sharing the plan would not remove those costs. A dedicated plan/database is not the baseline and needs a demonstrated need, capacity review and approval within CU financing. The recommended in-process module trades independent deployment for lower cost and integration effort; it does not isolate process or database failures.

## 2. What the repositories contain

Static review of Common Understanding `cd62f4e` and AnythingApp `1c5ea70` at `C:\Code\AnythingApp`. “Present” means implementation exists, not that a feature has passed a build, exercised a live integration, or operated with real users. AnythingApp paths below are relative to that checkout.

| Area | Evidence and implication |
| --- | --- |
| Core surfaces | [Architecture](../.mex/context/architecture.md), [World Briefing](2026-12-28_world-events-executive-briefing.md), and [shared layout](../CommonUnderstanding/Views/Shared/_Layout.cshtml) show clear existing navigation and read paths. CU retains the briefing, discussion, references, graph, and private projects. No homepage or briefing redesign is needed. |
| Identity and storage | CU's [startup](../CommonUnderstanding/Program.cs) and [account controller](../CommonUnderstanding/Controllers/AccountController.cs) use a custom account/cookie flow with account revalidation; its hosted store is Azure SQL. AnythingApp's `CollectiveMvcApp/Program.cs` uses ASP.NET Core Identity and `CollectiveDbContext` with Npgsql/NetTopologySuite. Its local-marketplace migration enables PostGIS. A common framework does not imply interchangeable accounts, stores, or migrations. |
| Best reuse candidate | `Controllers/ServiceRequestsController.cs`, `Views/ServiceRequests/`, and `Data/CollectiveDbContext.cs` already implement browse, create, apply and accept around `ServiceRequest` and `OnboardingMatch`. Do not carry over public reads or automatic candidate lookup. The details form posts `requestId` while `Apply` expects `id`. `Accept` checks ownership, but the shown action does not require an open, unexpired request or an eligible recorded applicant. Do not promise notifications or contact unless actually delivered. |
| Broader matching | `MATCHING-THEORY.md` describes matching productive capacity to needs, not merely a jobs board. `MatchingService.cs` has multiple channels, and `OnboardingController.cs` can persist both résumé bytes and extracted text. Matching can fall back to résumé text when public skills are absent. Do not reuse that inference path in the first version; manual applications are sufficient. |
| Job discovery | The April `LAUNCH-READINESS-REVIEW.md` is historical. `JobAggregationService.cs` now registers Canadian Job Bank, Adzuna, Careerjet and Remotive adapters among others; `CanadianJobBankAdapter.cs` now calls JSON, not the scraper described in the review. Availability, rights, local coverage and freshness were not verified. The quick-view JSON route is a companion UI endpoint, not a CU integration contract. |
| Other domains | `CollectiveDbContext.cs` and the feature controllers register offers, regional nodes, governance, union/government participation, solidarity funds, time banking, wages, ride-share/delivery, local marketplace, and construction. `MarketplacePaymentService.cs` includes Stripe integration; this is not proof of settlement, reconciliation or compliance. `IMPLEMENTATION-PLAN.md`, `FIT-GAP-ANALYSIS.md`, and `ECONOMIC-BOOTSTRAP-PLAN.md` describe ambition and historical gaps, not release criteria. `DbSeeder.cs` explicitly labels many examples provisional; do not present them as real community activity. |
| Hosting and delivery | The [CU deployment record](../.azure/deployment-plan.md) documents the existing core App Service, Azure SQL and edge. AnythingApp's `README-DEPLOYMENT.md` and two workflows point to App Service and .NET 9; one workflow uses OIDC, one uses a publish profile. This review did not verify the old app's Azure state or find a tracked automated test project in AnythingApp. |

## 3. First workflow and access boundaries

1. **Discover:** Open `/community-action` from CU Resources. Signed-out visitors are redirected to the normal CU login.
2. **Access:** Reuse the current CU session for every signed-in account. No separate login or account provisioning.
3. **Post:** Post a non-monetary request with a title, description and optional location. Add a dedicated moderation workflow only when needed.
4. **Respond:** Another authorized account expresses interest once. The requester can see and accept the recorded response, then close the request. Do not collect or exchange contact details or promise notifications in this slice.
5. **Return:** The normal CU navigation remains available. Do not index requests in CU search, add them to the briefing/feed, or use CU belief or reputation scores to rank applicants. Participation does not endorse a theory or influence CU recommendations or adjudication.

### Data and authorization boundaries

| Area | Authoritative data | Shared with the module |
| --- | --- | --- |
| CU core | Accounts, arguments, references, graph, private projects, worldview and briefing interactions | Existing verified account ID for membership and ownership. No export of credentials, email, beliefs, private projects, reputation or activity history. |
| Community Action module | Requests, responses and outcomes | No request or applicant data in core feeds or analytics. |

Use small module tables and an additive EF migration under CU's existing conventions. Enforce sign-in and record ownership server-side. Reuse CU account validation and antiforgery. Prototype records are disposable: edit or reset them as needed without touching unrelated CU data. No cleanup workflow, retention tooling or dedicated audit store for this slice.

**Later, only with a demonstrated need:** an access-restricted request may link back to an explicitly public CU source. If independent release cadence or sustained load justifies a separate CU-funded service, first define a narrow versioned contract, service identity, independent health and rollback, and a migration plan for action records only. If the second site serves users directly, use approved federation with separate clients and service-local authorization; do not share raw cookies or link users by email. The core must continue to work if the service is down.

## 4. Build order

1. Port a thin CU-native slice: browse, post, express interest, accept and close. Create only the request and response records needed for it. Accept only a recorded response, prevent duplicates, and skip scoring, mail, generalized moderation and other unneeded subsystems. Do not import AnythingApp records, workers or provider integrations.
2. Build the changed app. When deploying, apply the small migration and deploy through the existing CU path, then walk through the new flow once on the sole Azure instance. If not deploying, verify at the cheapest available point that exercises the actual change. Fix concrete blockers rather than adding process.
3. Build the next demonstrated capability when the slice works. Leave invitations, formal moderation, dashboards, broader test coverage and split hosting until the MVP or a concrete need warrants them.

Both reviewed projects target `net9.0`; [Microsoft's support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) lists November 10, 2026 as .NET 9 end of support. Track the move to .NET 10 LTS, but do not make it a prerequisite for implementing the prototype unless the existing toolchain or host actually blocks the work. There is no need to upgrade or deploy AnythingApp to port this slice.

### Follow-on scopes and prerequisites

- **Member offers / matching:** start with volunteered skills and clear visibility controls. Evaluate suggestions against actual outcomes and give members a way to correct tags or opt out. Keep private data, including résumé-derived skills, out of public and cross-service results.
- **Employment transition / job discovery:** validate provider rights, retrieval success, freshness, geographic coverage and deduplication from the actual host. Show source, date and direct apply link; handle expired/empty results visibly. Review résumé threat model, consent and deletion before enabling uploads or parsing. Never infer employment suitability from CU beliefs.
- **Nodes, governance and economic participation:** validate real governance ownership and participant rules first. A pledge may be an opt-in policy within a future community; no inherited badge, ideological eligibility or “AI-free” assertion for CU. See the [node analytics plan](2026-12-30_community-action-analytics-plan.md) for the proposed evidence, work planning, and resource allocation workflow.
- **Money and logistics:** payment flows, escrow, construction protections, funds, wage guarantees, rides, delivery, and GPS stay disabled until separately scoped. They require applicable legal/privacy and operator review, fraud/abuse playbooks, appropriate insurance or licensed partners where applicable, and operational tests for disputes, refunds, reconciliation or location access as relevant.

## 5. Azure operating model (proposal, not a deployment)

| Component | Development plan |
| --- | --- |
| Web and edge | Reuse CU's existing Linux App Service plan, domain and origin. Verify authorization-sensitive `/community-action` responses are not cached. No new App Service, hostname, resource group or edge service. |
| Database | Reuse CU's existing Azure SQL database with additive, module-owned tables. Do not add background polling that could keep serverless SQL awake. |
| Configuration and release | Reuse CU's deployment pipeline and access controls. No deployment slots, staging, mail provider, scheduler or external identity service required. |
| Capacity and cost | No new paid resources or load-test campaign. Use existing CU diagnostics and cost reporting if the feature causes a concrete issue; reduce scope before adding infrastructure. |

This plan proposes no infrastructure creation, budget increase, or changes to credit-milestone resources.

## 6. Minimal verification

### Running development checklist

Checked means implemented; unverified hosted behavior is tracked separately. Update this checklist whenever a slice ships or a hosted check passes.

- [x] Ship the signed-in request board: post, offer help, accept and close.
- [x] Group Community Action into requests, work transition, and cooperative-economy planning resources.
- [x] Ship a private starter plan, opt-in profile adviser, and recent job listings with source attribution.
- [x] Ground adviser leads in retrieved listings and cooperative suggestions in catalog roles, not invented vacancies.
- [x] Add a short optional card interview with skip, back, and an editable review before sharing.
- [x] Walk through the request lifecycle on Azure with two developer accounts. On 2026-12-30, the user posted the labeled test request, offered help from a second account, and accepted and closed it as the owner. The hosted owner view showed both Closed and Accepted. The test record was left closed.
- [x] Walk through the signed-in interview and adviser locally using a synthetic profile and model/feed fixtures. Verified selective sharing, remote-only filtering, partial-feed warnings, source links, a catalog-backed contribution with a first step, and exactly one retry after a malformed reply. No hosted records or external providers were used in this check.
- [ ] Check the interview and live adviser with a synthetic signed-in profile on Azure; review job relevance, missing requirements and cooperative next steps.
  - 2026-12-30: The user reported that the adviser worked after the retry fix. This does not yet verify recommendation quality or the full interview flow.
- [ ] Pilot the interview with consenting users; improve questions that misread constraints, confuse interest with skill, or omit important work needs.
- [x] Ship opt-in member offers and manual selection of a response. Owners can close a post normally or explicitly record that accepted help was delivered. Private intake and interview data are not used. Applied the additive migration and verified the hosted sign-in gate on December 30, 2026.
- [ ] Walk through member offers on Azure with two developer accounts, including verifying that closing and reporting delivery are distinct.
  - 2026-12-30: Two synthetic-account HTTP walkthroughs passed locally. Both posted an offer, requested help, and accepted the response. Closing normally left the delivery count at zero; marking help delivered incremented it to one. Signed-in Azure verification remains open; no hosted test posts were created.
- [ ] Pilot a real community group with named organizers and agreed membership and moderation rules.
- [ ] Scope payments or logistics separately only if there is demand and accountable ownership.

The interview borrows from [O*NET's work-interest framework](https://www.onetcenter.org/IP.html) for activity preferences, the [Theory of Work Adjustment](https://vpr.psych.umn.edu/theory-work-adjustment) for person–environment fit, and [Social Cognitive Career Theory](https://doi.org/10.1006/jvbe.1994.1027) for keeping confidence, practice and practical barriers distinct. The cards are original prompts, not validated scales or a RIASEC score. Responses are temporary, skipped answers produce no inference, and only notes the user adds to the editable profile can be sent with the existing per-request consent. The interview does not infer personality, ability, eligibility, or psychological conditions.

- Use an existing developer account and a throwaway request to check the path once. Reuse developer accounts where distinct actors are necessary; do not build a fixture system. Check that a signed-out visitor cannot reach the board. No second walkthrough, broad regression suite or standalone cost review by default.
- If the module breaks the shared app, revert the deployment or disable the route using existing configuration. Reset only disposable module records if needed; leave unrelated CU data alone.

### Use the first slice

Apply the `AddCommunityAction` migration through CU's existing database deployment path. Sign in with any existing Common Understanding account and open **Resources → Community Action**. No separate login or allowlist is required. Use two accounts to post, offer help, accept the offer and close the request. The board shows the latest 50 requests.

The Community Action hub separates three paths: **Ask for or offer help** opens the request board (`/community-action/requests`); **Find work or make a plan** offers recent listings and a private starter plan independently; **Explore cooperative economy ideas** opens the six-phase proposal and its planning resources. The existing detail and transition URLs still work. Posting makes a request visible to signed-in members; accepting an offer records one selection without sending a notification or arranging contact. The economy examples and staffing projections are not services, job openings, or affiliations.

Independent deployment, moderation workflows and access for real users are future decisions, not prerequisites.

### Alternative economies and job-loss intake

Community Action includes the original AnythingApp six-phase theory page, all 88 profession assumptions in a population-based viability view, and all five industrial supply chains with stage-level targets. The community directory links parent organizations and child nodes using explicitly illustrative relationships; it does not import live membership or partner records. The matching page reports actual CU request-board counts rather than copying AnythingApp's live totals. Current profession staffing, industrial job ladders, node membership and editing are not available in CU.

The guided job-loss intake saves one editable record per signed-in CU account and gives a starter plan based on situation, urgency and preferences. Answers do not appear on the board. The intake migration is already applied to the existing Azure app; the economy and network pages add no schema changes.

### Transition adviser and live listings (Azure development)

Deployed to `common-understanding-v2` on 2026-12-30 without schema changes. Azure reported a successful deployment; the health endpoint returned HTTP 200, and the intake, plan and board redirected signed-out requests to CU login. The signed-in adviser and feed retrieval were not exercised on Azure.

- Save the intake, then review and optionally edit the work profile on the starter plan. With explicit consent, CU sends only that profile, a shortlist of recent listing titles and locations, and catalog role descriptions through its existing model chain and AI access policy. It does not send account identity or other intake answers, run Wikipedia lookup, or save the submitted profile or generated reply. Feed providers receive only fixed feed requests. Job leads are limited to the retrieved shortlist, and cooperative contributions reference planning roles, not vacancies. Both are suggestions for the job seeker, not applicant assessments or eligibility decisions.
- The signed-in [job board](../CommonUnderstanding/Views/CommunityAction/Jobs.cshtml) also works without an intake. It searches a bounded sample of recent listings by job title, employer, source-listed location and remote status. Only attributed listing metadata is shown, with source links and a separate apply link where the feed supplies one. Feed requests use fixed URLs: search terms and intake data stay in CU. Each feed is checked on demand, cached for an hour on success (at least five minutes on failure), and reported separately. Listings with a known expiry in the past are excluded, but postings may close sooner.
- Enabled feeds: [Arbeitnow](https://www.arbeitnow.com/blog/job-board-api) (Europe and UK; contact the provider before commercial use), [Remote OK](https://remoteok.com/api) (followed source links and no logo), [Jobicy](https://jobicy.com/jobs-rss-feed) (free listing links, not the paid direct ATS tier), [We Work Remotely](https://weworkremotely.com/remote-job-rss-feed), and [Himalayas](https://himalayas.app/api) (source and unchanged apply URL). Canada Job Bank and USAJOBS are link-outs; no approved live integration is configured. Remotive is excluded because its public API terms restrict using listings to collect signups. Recheck provider permissions and quotas before opening the board to real users.
- No schema changes, paid job APIs, background polling, résumé uploads, applicant ranking or automated applications.
- Adviser reliability: a rejected model reply triggers at most one budgeted retry within the existing request deadline. Both replies must pass the same listing and role validation. Logs record the failure category and response length, not profile or reply text.
