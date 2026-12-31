using System.ComponentModel.DataAnnotations;

namespace CommonUnderstanding.Models.CommunityAction;

public sealed class PlanningNode
{
    public Guid Id { get; set; }
    [MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(450)] public string StewardId { get; set; } = "";
    [MaxLength(450)] public string? ReaderId { get; set; }
    [MaxLength(600)] public string? Purpose { get; set; }
    [MaxLength(160)] public string? AreaServed { get; set; }
    [MaxLength(200)] public string? Themes { get; set; }
    [MaxLength(600)] public string? Needs { get; set; }
    [MaxLength(600)] public string? Contributions { get; set; }
}

public sealed class EditNodeDraft
{
    [Required, StringLength(120)] public string Name { get; set; } = "";
    [StringLength(600)] public string? Purpose { get; set; }
    [StringLength(160)] public string? AreaServed { get; set; }
    [StringLength(200)] public string? Themes { get; set; }
    [StringLength(600)] public string? Needs { get; set; }
    [StringLength(600)] public string? Contributions { get; set; }

    public static EditNodeDraft From(PlanningNode node) => new()
    {
        Name = node.Name, Purpose = node.Purpose, AreaServed = node.AreaServed,
        Themes = node.Themes, Needs = node.Needs, Contributions = node.Contributions
    };
}

public sealed record NodeDraft(Guid Id, bool CanEdit, EditNodeDraft Profile);

public sealed class NodeWorkItem
{
    public Guid Id { get; set; }
    public Guid NodeId { get; set; }
    [MaxLength(200)] public string Objective { get; set; } = "";
    [MaxLength(300)] public string? SuccessMeasure { get; set; }
    public DateOnly? StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public Guid? DependsOnId { get; set; }
    [MaxLength(400)] public string? Assumption { get; set; }
    public Guid? PublicEvidenceId { get; set; }
    public DateTime RecordedAtUtc { get; set; }
}

public sealed class CreatePlanningNode
{
    [Required, StringLength(120)] public string Name { get; set; } = "";
    [StringLength(100)] public string? ReaderUsername { get; set; }
}

public sealed class CreateNodeWorkItem
{
    [Required, StringLength(200)] public string Objective { get; set; } = "";
    [StringLength(300)] public string? SuccessMeasure { get; set; }
    public DateOnly? StartsOn { get; set; }
    public DateOnly? EndsOn { get; set; }
    public Guid? DependsOnId { get; set; }
    [StringLength(400)] public string? Assumption { get; set; }
    [StringLength(2048)] public string? PublicEvidenceLink { get; set; }
}

public sealed record PlanningWorkspace(PlanningNode Node, bool IsSteward, IReadOnlyList<NodeWorkItem> Work,
    IReadOnlyDictionary<Guid, string> PublicEvidence, CreateNodeWorkItem Input);
