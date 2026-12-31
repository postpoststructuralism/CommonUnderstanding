namespace CommonUnderstanding.Models.CommunityAction;

public enum ServicePlanningStatus { NotAssessed, Local, ExistingProvider, Shared, NotPractical }

public sealed record CoverageItem(string Name, string Group, bool Essential = true);
public sealed record CoverageDecision(ServicePlanningStatus Status, string Note, string? Provider = null,
    IReadOnlyList<string>? CoveredSlugs = null);
public sealed record CoverageSlot(CoverageItem Item, CoverageDecision? Decision, NetworkNode? ProvidingNode,
    IReadOnlyList<NetworkNode> CoveredNodes);

public static class EssentialServicePlanning
{
    private static readonly CoverageItem[] Services =
    [
        new("Fire & emergency services", "Safety and health"),
        new("Police", "Safety and health"),
        new("Community safety services", "Safety and health"),
        new("Medical / paramedic services", "Safety and health"),
        new("Public health services", "Safety and health"),
        new("Construction", "Infrastructure and mobility"),
        new("Building & property services", "Infrastructure and mobility"),
        new("Roads & transportation infrastructure", "Infrastructure and mobility"),
        new("Water & wastewater", "Infrastructure and mobility"),
        new("Waste management", "Infrastructure and mobility"),
        new("Public transit", "Infrastructure and mobility"),
        new("Traffic management", "Infrastructure and mobility"),
        new("Active transportation", "Infrastructure and mobility", false),
        new("Parks & green spaces", "Infrastructure and mobility", false),
        new("Social services", "Community and environment"),
        new("Child care services", "Community and environment"),
        new("Environmental services", "Community and environment"),
        new("Recreation services", "Community and environment", false),
        new("Library services", "Community and environment", false),
        new("Municipal governance", "Governance and support"),
        new("Financial services", "Governance and support"),
        new("Legal services", "Governance and support"),
        new("Urban planning", "Governance and support"),
        new("Information technology", "Governance and support"),
        new("Human resources", "Governance and support"),
        new("Economic development", "Governance and support", false),
        new("Communications & engagement", "Governance and support", false)
    ];

    private static readonly Dictionary<(string Node, string Item), CoverageDecision> Decisions = new()
    {
        [("bc", "Construction")] = new(ServicePlanningStatus.Shared,
            "A regional pool of qualified trades and equipment could accept requests from these local nodes.",
            CoveredSlugs: ["victoria", "kelowna", "prince-george"]),
        [("vancouver", "Construction")] = new(ServicePlanningStatus.Local,
            "This example considers a local network of qualified contractors first."),
        [("victoria", "Police")] = new(ServicePlanningStatus.NotPractical,
            "A separate police service is outside this example node's remit."),
        [("vancouver", "Water & wastewater")] = new(ServicePlanningStatus.ExistingProvider,
            "This example relies on existing public infrastructure rather than proposing a duplicate service.",
            Provider: "Municipal and regional utilities (illustrative; verify locally)")
    };

    public static IEnumerable<CoverageSlot> For(NetworkNode node, IReadOnlyList<NetworkNode> ancestors,
        IEnumerable<CoverageItem> items)
    {
        foreach (var item in items)
        {
            var provider = node;
            if (!Decisions.TryGetValue((node.Slug, item.Name), out var decision))
            {
                foreach (var ancestor in ancestors.Reverse())
                {
                    if (!Decisions.TryGetValue((ancestor.Slug, item.Name), out var candidate)
                        || candidate.Status != ServicePlanningStatus.Shared
                        || candidate.CoveredSlugs?.Contains(node.Slug) != true) continue;
                    provider = ancestor;
                    decision = candidate;
                    break;
                }
            }

            var coveredNodes = decision?.CoveredSlugs?.Select(slug => EconomyCatalog.Nodes.Single(n => n.Slug == slug)).ToArray() ?? [];
            yield return new(item, decision, decision?.Status == ServicePlanningStatus.Shared ? provider : null, coveredNodes);
        }
    }

    public static IReadOnlyList<CoverageItem> MunicipalServices => Services;
}
