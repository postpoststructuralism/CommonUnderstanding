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

    private static readonly NetworkNode[] OriginalNodes =
    [
        new("regional-network", "Regional coordination network", "Parent organization (example)", null,
            "A federation can coordinate logistics and shared purchasing while local nodes retain control over their own services and priorities."),
        new("greater-toronto", "Greater Toronto Regional Hub", "Metropolitan geographic node", "regional-network",
            "Coordinates logistics across local communities. Its planning need is local organizers.", IsGeographic: true),
        new("hamilton", "Hamilton Steel & Manufacturing Collective", "Local manufacturing node", "regional-network",
            "Maps fabrication skills and equipment to retraining needs and alternative industry connections."),
        new("union-network", "Union transition network", "Parent organization (example)", null,
            "A union network can coordinate retraining, representation and portable credentials across locals."),
        new("ottawa-federal", "Ottawa Federal Workers Collective", "Federal union node", "union-network",
            "The source example explores how policy expertise and a federal network might help displaced workers find alternative employment."),
        new("six-nations", "Six Nations of the Grand River Economic Circle", "Indigenous nation node", null,
            "An independent source example emphasizing community-controlled data and governance. Participation and any linkage must be decided by the community itself.", IsGeographic: true),
        new("coop-network", "Worker cooperative federation", "Parent organization (example)", null,
            "An umbrella for independent worker-owned businesses to share training, equipment and procurement."),
        new("repair-coop", "Local repair cooperative", "Cooperative node (example)", "coop-network",
            "An example of pooling tools and repair skills without transferring local ownership to the federation.")
    ];

    public static IReadOnlyList<NetworkNode> Nodes { get; } = BuildNodes();

    private static IReadOnlyList<NetworkNode> BuildNodes()
    {
        var nodes = new List<NetworkNode>(OriginalNodes);
        (string Slug, string Name, (string Slug, string Name)[] Places)[] regions =
        [
            ("bc", "British Columbia", [("vancouver", "Vancouver"), ("victoria", "Victoria"), ("kelowna", "Kelowna"), ("prince-george", "Prince George")]),
            ("alberta", "Alberta", [("calgary", "Calgary"), ("edmonton", "Edmonton"), ("red-deer", "Red Deer"), ("lethbridge", "Lethbridge")]),
            ("prairies", "Saskatchewan and Manitoba", [("saskatoon", "Saskatoon"), ("regina", "Regina"), ("winnipeg", "Winnipeg"), ("brandon", "Brandon")]),
            ("ontario", "Ontario", [("toronto", "Toronto"), ("ottawa", "Ottawa"), ("london", "London"), ("thunder-bay", "Thunder Bay")]),
            ("quebec", "Quebec", [("montreal", "Montreal"), ("quebec-city", "Quebec City"), ("sherbrooke", "Sherbrooke"), ("gatineau", "Gatineau")]),
            ("atlantic", "Atlantic Canada", [("halifax", "Halifax"), ("moncton", "Moncton"), ("charlottetown", "Charlottetown"), ("st-johns", "St. John's")]),
            ("north", "Northern Canada", [("whitehorse", "Whitehorse"), ("yellowknife", "Yellowknife"), ("iqaluit", "Iqaluit")])
        ];
        (string Slug, string Name, string Description)[] activities =
        [
            ("food", "Food exchange", "A group could coordinate demand for staples, surplus food and shared storage."),
            ("repair", "Repair and tool sharing", "A group could pool tools and match repair needs to available skills."),
            ("training", "Skills and training", "A group could organize peer training and share places to practise new skills."),
            ("supply", "Shared purchasing", "A group could combine orders while letting each participant decide what to commit.")
        ];
        foreach (var (region, name, places) in regions)
        {
            nodes.Add(new(region, name, "Regional example", "regional-network",
                $"Explore how local groups in {name} could coordinate across communities.", IsGeographic: true));
            foreach (var (place, placeName) in places)
            {
                nodes.Add(new(place, placeName, "Local area example", region,
                    $"Explore possible economic nodes serving {placeName}.", IsGeographic: true));
                foreach (var (activity, title, description) in activities)
                    nodes.Add(new($"{place}-{activity}", $"{placeName} {title}", "Local activity example", place, description, activity));
            }
        }
        foreach (var (activity, title, description) in activities)
            nodes.Add(new($"cooperative-{activity}", $"{title} network", "Thematic example", "coop-network", description, activity));
        return nodes.AsReadOnly();
    }
}

public sealed record NetworkNode(string Slug, string Name, string Kind, string? ParentSlug, string Description,
    string? Activity = null, bool IsGeographic = false);
public sealed record ViabilityScenario(int Population, IReadOnlyList<EconomyCatalog.ProfessionModel> Professions);
public sealed record NetworkNodeDetail(NetworkNode Node, IReadOnlyList<NetworkNode> Ancestors, IReadOnlyList<NetworkNode> Children,
    IReadOnlyList<NetworkNode> Peers, NetworkPlanningProfile Profile);
public sealed record MatchingOverview(int Posts, int Accepted, int ClosedWithAcceptance, int HelpDelivered);
