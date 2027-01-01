using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CommonUnderstanding.Models.CommunityAction;

public sealed class NodeExchange
{
    public Guid Id { get; set; }
    public Guid RequesterId { get; set; }
    public Guid ProviderId { get; set; }
    [MaxLength(160)] public string Need { get; set; } = "";
    public DateOnly Day { get; set; }
    public int Needed { get; set; }
    public int? FirstOption { get; set; }
    public int? SecondOption { get; set; }
    public int? Committed { get; set; }
    [MaxLength(400)] public string? DecisionNote { get; set; }
    public int? Delivered { get; set; }
    [ConcurrencyCheck] public Guid Version { get; set; } = Guid.NewGuid();
}

[PrimaryKey(nameof(NodeId), nameof(Day))]
public sealed class NodeVolunteerCapacity
{
    public Guid NodeId { get; set; }
    public DateOnly Day { get; set; }
    public int Confirmed { get; set; }
    public int Allocated { get; set; }
    [ConcurrencyCheck] public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed record NodeExchangeDetail(NodeExchange Plan, Guid NodeId, int Confirmed, int Allocated, bool Connected)
{
    public bool IsRequester => Plan.RequesterId == NodeId;
    public int Available => Confirmed - Allocated;
}

public sealed record NodeExchangeIndex(PlanningNode Node, IReadOnlyList<EconomicConnectionRow> Partners, IReadOnlyList<NodeExchange> Plans);
