using System.Text.Json;

namespace CommonUnderstanding.Models.CommunityAction;

public sealed record EconomyCatalog(IReadOnlyList<EconomyCatalog.ProfessionModel> Professions, IReadOnlyList<EconomyCatalog.ChainModel> Chains)
{
    public static EconomyCatalog Source { get; } = Load();

    private static EconomyCatalog Load()
    {
        using var stream = typeof(EconomyCatalog).Assembly.GetManifestResourceStream("CommonUnderstanding.Data.CommunityActionEconomy.json")
            ?? throw new InvalidOperationException("Community Action economy catalog is missing.");
        return JsonSerializer.Deserialize<EconomyCatalog>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException("Community Action economy catalog is empty.");
    }

    public sealed record ProfessionModel(string Name, string Category, string Description, int PerThousand, string Priority);
    public sealed record ChainModel(string Code, string Name, string Description, IReadOnlyDictionary<string, int> Segments);

    public static IReadOnlyList<NetworkNode> Nodes { get; } =
    [
        new("regional-network", "Regional coordination network", "Parent organization (example)", null,
            "A federation can coordinate logistics and shared purchasing while local nodes retain control over their own services and priorities."),
        new("greater-toronto", "Greater Toronto Regional Hub", "Metropolitan geographic node", "regional-network",
            "Coordinates logistics across local communities. Its planning need is local organizers."),
        new("hamilton", "Hamilton Steel & Manufacturing Collective", "Local manufacturing node", "regional-network",
            "Maps fabrication skills and equipment to retraining needs and alternative industry connections."),
        new("union-network", "Union transition network", "Parent organization (example)", null,
            "A union network can coordinate retraining, representation and portable credentials across locals."),
        new("ottawa-federal", "Ottawa Federal Workers Collective", "Federal union node", "union-network",
            "The source example explores how policy expertise and a federal network might help displaced workers find alternative employment."),
        new("six-nations", "Six Nations of the Grand River Economic Circle", "Indigenous nation node", null,
            "An independent source example emphasizing community-controlled data and governance. Participation and any linkage must be decided by the community itself."),
        new("coop-network", "Worker cooperative federation", "Parent organization (example)", null,
            "An umbrella for independent worker-owned businesses to share training, equipment and procurement."),
        new("repair-coop", "Local repair cooperative", "Cooperative node (example)", "coop-network",
            "An example of pooling tools and repair skills without transferring local ownership to the federation.")
    ];
}

public sealed record NetworkNode(string Slug, string Name, string Kind, string? ParentSlug, string Description);
public sealed record ViabilityScenario(int Population, IReadOnlyList<EconomyCatalog.ProfessionModel> Professions);
public sealed record NetworkNodeDetail(NetworkNode Node, NetworkNode? Parent, IReadOnlyList<NetworkNode> Children);
public sealed record MatchingOverview(int Posts, int Accepted, int ClosedWithAcceptance, int HelpDelivered);
