# Community Action: analytics for node planning

**Date:** 2026-12-31 · **Status:** Private drafts, opt-in discovery, mutual connections, and a cross-node volunteer-hours pilot implemented.

From a node's **Listing and connections** screen, open **Plan shared work**. A node manager sends a need for a specific day to a connected node. The provider enters the total confirmed volunteer hours for its node that day and proposes up to two options. The comparison shows hours still needed and provider capacity remaining. Proposals don't reserve hours. The requester's acceptance reserves one feasible option against the shared daily total; the requester can later record actual hours received. The two node managers alone can see each plan. This pilot doesn't manage individual volunteer schedules, cancellations, materials, or payments. Disconnecting prevents new agreements but preserves existing commitments and delivery records.

Switch between **Hierarchy** and **Map** in the example network. The map adapts AnythingApp's ride-share Leaflet/OpenStreetMap setup and uses approximate regional and city centres. Co-located nodes share a marker, node profiles link to their location, and a text list works without the map. Unlocated examples and member listings are not assigned inferred coordinates.

Hierarchy separates geography, work and labour, cooperative activities, and independent communities into labeled branches. Expand a region to jump directly to its local areas, or open any branch to see its node profile.

The geographic overview puts example decisions and unassessed counts next to the node name. Each count opens a filtered Services view. Decision cards show the providing node and scope without opening the full catalog.

**Browse first:** **Community Action → Browse the economic node network** opens a seeded example hierarchy patterned on AnythingApp. Node profiles describe needs, potential contributions, roles, infrastructure, cooperation, and a worked planning example. Follow child and peer links or use breadcrumbs to go back up. The examples require no database seed, are not actual activity or affiliations, and are separate from opt-in member listings.

Geographic examples open on an **Overview** that shows only recorded decisions and counts what remains unassessed. **Services** contains the full municipal catalog (AnythingApp's 25 definitions plus separate police and construction slots), with filters for recorded decisions and unassessed entries. **Sectors & roles** contains the reference catalog's 18 sectors and 88 staffing roles. **Network** jumps to related nodes. Unassessed does not mean absent. Shared arrangements name the providing node and areas in scope; a local decision takes precedence. These are examples, not verified coverage, vacancies, or operating services. Editing member-node plans is not part of this slice.

## What to build first

Make the **economic node** the primary object: a group that coordinates what it needs, what it can contribute, and what it can do with other groups. Let people start a private draft and return whenever they have more to add. Require only a name to save; allow purpose, area served, themes, needs, and capabilities to mature independently. The draft creator manages the draft, but does not gain authority to represent a community or commit others' resources. Work planning is one tool inside the node, not its onboarding screen or reason to exist.

Open **Community Action → Build an economic node → Start a node draft**. Use the node list to resume a draft. Existing work plans and invited readers are preserved. From the profile, **Manage listing and connections** lets the creator preview, edit, and publish a separate listing showing only a name and optional area and themes to signed-in members. Draft edits don't change the listing.

Use **Find other nodes** to filter published listings by area or theme. Your own matching listings are marked and link back to their settings. A listed node can ask another listed node to collaborate by geography or theme, or ask to join its federation. Only the receiving node's creator can accept. Either side can disconnect; removing a listing also removes its connections and requests. None of these actions exposes private work or commits resources.

Today the [economy catalog](../CommonUnderstanding/Models/CommunityAction/EconomyCatalog.cs) supplies illustrative nodes, profession ratios, and supply-chain segments. The [viability view](../CommonUnderstanding/Views/CommunityAction/Viability.cshtml) scales staffing assumptions by population; it does not measure available workers. An accepted board response is not delivered help or a capacity commitment. Do not promote examples, listings, or member offers into operational records automatically.

### How nodes connect

- **Geography:** describe an area served at a useful scale (neighbourhood, municipality, or region), without requiring an address or forcing geographically dispersed groups into a location. Shared geography helps discovery; it does not imply membership.
- **Theme:** use shared activities or needs such as food production, tool repair, or training. Nodes can have multiple themes and connect across regions. A shared tag is a discovery signal, not a formal relationship.
- **Aggregation:** represent voluntary membership in a federation or coordinating node as an explicit, directional relationship. Keep it separate from thematic or geographic association. Membership grants neither access to private records nor authority to allocate resources; allow only explicitly shared totals and avoid double counting across overlapping affiliations.

Example: a neighbourhood bakery node can serve a local area, exchange surplus with a nearby food distribution node, and join a regional grain-buying federation. The connections are independent; none automatically commits the bakery's stock or labour.

## Reuse CU's tools without merging the two domains

| CU capability | Use in Community Action | Boundary |
| --- | --- | --- |
| [Public argument lookup](../CommonUnderstanding/Services/Social/RelatedPublicArgumentsService.cs) and the [Understanding Graph](../CommonUnderstanding/Controllers/UnderstandingGraphController.cs) | Attach published contributions as evidence for an assumption and expose their supporting or conflicting context as human-readable links. | A CU graph node represents an analytical concept; a Community Action node represents a group. Keep separate identities and recheck source visibility on read. No reverse publishing or indexing. |
| [Decision Support](../CommonUnderstanding/Services/DecisionSupportService.cs) | Reuse its presentation of evidence, contested premises, stakeholder input and reasoning traces for a side-by-side option review. | Its current service takes an argument ID and applies argument-specific confidence and consensus rules. Do not call it on private node data, turn its confidence into a priority score, or treat CU votes as local approval. |
| [Emergent Conclusions](../CommonUnderstanding/Services/EmergentConclusionsEngine.cs) | Adapt the finding-to-action pattern: flag unsupported assumptions, missing capacity, dependency conflicts, and stale inputs; give each finding an owner or next step. | Start with deterministic rules scoped to the node. Do not feed plans into the public report engine or run deep analysis automatically. |
| [Epistemic calibration](../CommonUnderstanding/Controllers/EpistemicCalibrationController.cs) | Later, borrow the pattern of dated predictions and observed outcomes to improve demand and duration estimates. | Keep planning estimates and outcomes node-scoped. No public user scoring or probability claims from tiny samples. |

Use the existing MVC, EF Core, and sign-in stack. Add a small node-scoped planning service that combines authorized reads, deterministic calculations, and a bounded evidence projection. Do not extract a generic analytics platform or write fake CU arguments to make existing services fit.

## Build in three slices

1. **Build a node at your own pace.** Save and resume a private draft, add its purpose, optional area and themes, and record one need or capability without committing it. Preview what would be shared before opting into discovery. Keep the illustrative directory separate and preserve any existing private planning records.
2. **Find and connect nodes.** Find opted-in profiles by area or theme. Pilot explicit relationship requests with two test nodes, including voluntary aggregation. Both nodes must agree before the relationship becomes active. Discovery shows only the profile fields each node chose to share; neither a match nor a confirmed connection moves resources.
3. **Plan economic activity across nodes.** Start with one concrete need and one proposed contribution. Distinguish catalog estimates, assessed capacity, tentative offers, confirmed commitments, and deliveries. Compare two options for meeting the need using CU evidence and decision-review patterns; show remaining gaps, constraints and consequences. Require authorized, explicit agreement from both nodes before a shared commitment becomes live. Review what was delivered and adjust the next plan.

## Verification and pilot exit criteria

- Verify that a name-only draft can be saved, resumed and changed without appearing in discovery. With two synthetic nodes, verify opted-in discovery by area and theme, mutual acceptance of a connection, and that aggregation does not grant private data access or allocate anything.
- Later, compare two plans with **8 confirmed hours**: one needs **6** (2 remain), one needs **10** (2 unmet). Check that tentative capacity does not close the gap, reservations cannot double-book the same hours, and editing a draft does not change live allocations.
- Verify that unrelated accounts cannot access a private draft or obtain unshared fields through a connection. Check that withdrawn public sources no longer appear and that private node records are not indexed by CU analytics.
- For each slice, run focused checks and one signed-in hosted walkthrough on the existing development app with throwaway records. For the network pilot, success means two nodes can find each other and explicitly agree to a relationship without exposing private records or committing resources.

**Out of scope:** new infrastructure, AI or automatic allocation, applicant ranking, payments, importing private work-transition data, and treating public CU analysis as a grant of authority or as proof of local demand.
