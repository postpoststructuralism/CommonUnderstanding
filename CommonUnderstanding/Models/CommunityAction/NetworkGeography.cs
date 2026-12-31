namespace CommonUnderstanding.Models.CommunityAction;

public sealed record NetworkMapPlace(NetworkNode Place, double Latitude, double Longitude, IReadOnlyList<NetworkNode> Nodes);

public static class NetworkGeography
{
    private static readonly Dictionary<string, (double Latitude, double Longitude)> Centres = new()
    {
        ["bc"] = (54.5, -125), ["alberta"] = (55, -115), ["prairies"] = (54, -102),
        ["ontario"] = (50, -85), ["quebec"] = (52, -71), ["atlantic"] = (47, -61), ["north"] = (66, -106),
        ["vancouver"] = (49.28, -123.12), ["victoria"] = (48.43, -123.37),
        ["kelowna"] = (49.89, -119.50), ["prince-george"] = (53.92, -122.75),
        ["calgary"] = (51.05, -114.07), ["edmonton"] = (53.55, -113.49),
        ["red-deer"] = (52.27, -113.81), ["lethbridge"] = (49.69, -112.84),
        ["saskatoon"] = (52.13, -106.67), ["regina"] = (50.45, -104.62),
        ["winnipeg"] = (49.90, -97.14), ["brandon"] = (49.85, -99.95),
        ["toronto"] = (43.65, -79.38), ["ottawa"] = (45.42, -75.70),
        ["london"] = (42.98, -81.25), ["thunder-bay"] = (48.38, -89.25),
        ["montreal"] = (45.50, -73.57), ["quebec-city"] = (46.81, -71.21),
        ["sherbrooke"] = (45.40, -71.89), ["gatineau"] = (45.48, -75.70),
        ["halifax"] = (44.65, -63.57), ["moncton"] = (46.09, -64.78),
        ["charlottetown"] = (46.24, -63.13), ["st-johns"] = (47.56, -52.71),
        ["whitehorse"] = (60.72, -135.06), ["yellowknife"] = (62.45, -114.37),
        ["iqaluit"] = (63.75, -68.52), ["hamilton"] = (43.26, -79.87),
        ["six-nations"] = (43.07, -80.13)
    };

    public static IReadOnlyList<NetworkMapPlace> GroupPlaces(IReadOnlyList<NetworkNode> nodes) => nodes
        .GroupBy(node => node.Slug switch
        {
            "greater-toronto" => "toronto",
            "ottawa-federal" => "ottawa",
            _ when Centres.ContainsKey(node.Slug) => node.Slug,
            _ when node.ParentSlug is { } parent && Centres.ContainsKey(parent) => parent,
            _ => null
        })
        .Where(group => group.Key is not null)
        .Select(group =>
        {
            var slug = group.Key!;
            var (lat, lng) = Centres[slug];
            return new NetworkMapPlace(group.Single(node => node.Slug == slug), lat, lng,
                group.OrderBy(node => node.Slug != slug).ThenBy(node => node.Name).ToArray());
        }).ToArray();
}
