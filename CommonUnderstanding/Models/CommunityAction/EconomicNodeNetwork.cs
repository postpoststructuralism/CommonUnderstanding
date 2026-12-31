using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CommonUnderstanding.Models.CommunityAction;

public sealed class EconomicNodeListing
{
    [Key] public Guid NodeId { get; set; }
    [MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(160)] public string? AreaServed { get; set; }
    [MaxLength(200)] public string? Themes { get; set; }
}

public enum EconomicConnectionKind { Geography = 1, Theme, Federation }

[PrimaryKey(nameof(FromId), nameof(ToId), nameof(Kind))]
public sealed class EconomicNodeConnection
{
    public Guid FromId { get; set; }
    public Guid ToId { get; set; }
    public EconomicConnectionKind Kind { get; set; }
    public bool Accepted { get; set; }
}

public sealed record EconomicConnectionRow(Guid OtherId, string Name, EconomicConnectionKind Kind, bool Incoming, bool Accepted);

public sealed record EconomicDirectory(string? Area, string? Theme, IReadOnlyList<EconomicNodeListing> Listings,
    IReadOnlyList<EconomicNodeListing> OwnedListings, bool HasListings);

public sealed record EconomicListingReview(PlanningNode Node, EconomicNodeListing? Published,
    IReadOnlyList<EconomicConnectionRow> Connections);
