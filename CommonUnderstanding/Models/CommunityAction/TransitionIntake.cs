using System.ComponentModel.DataAnnotations;

namespace CommonUnderstanding.Models.CommunityAction;

public sealed class TransitionIntake
{
    [Key, MaxLength(128)] public string AccountId { get; set; } = "";
    public WorkSituation Situation { get; set; }
    public WorkUrgency Urgency { get; set; }
    [MaxLength(120)] public string? PreviousRole { get; set; }
    [MaxLength(500)] public string Skills { get; set; } = "";
    [MaxLength(120)] public string? Location { get; set; }
    [MaxLength(500)] public string? Interests { get; set; }
    public bool Remote { get; set; }
    public bool OpenToCooperatives { get; set; }
    public bool OpenToTimeBanking { get; set; }

    public TransitionIntakeInput ToInput() => new()
    {
        Situation = Situation, Urgency = Urgency, PreviousRole = PreviousRole,
        Skills = Skills, Location = Location, Interests = Interests, Remote = Remote,
        OpenToCooperatives = OpenToCooperatives, OpenToTimeBanking = OpenToTimeBanking
    };
}

public sealed class TransitionIntakeInput
{
    [Required, EnumDataType(typeof(WorkSituation))] public WorkSituation? Situation { get; set; }
    [Required, EnumDataType(typeof(WorkUrgency))] public WorkUrgency? Urgency { get; set; }
    [StringLength(120)] public string? PreviousRole { get; set; }
    [Required, StringLength(500)] public string Skills { get; set; } = "";
    [StringLength(120)] public string? Location { get; set; }
    [StringLength(500)] public string? Interests { get; set; }
    public bool Remote { get; set; }
    public bool OpenToCooperatives { get; set; }
    public bool OpenToTimeBanking { get; set; }
}

public enum WorkSituation
{
    [Display(Name = "I lost my job")] LostJob,
    [Display(Name = "My hours or income were reduced")] ReducedHours,
    [Display(Name = "I expect my job to change or end")] AtRisk,
    [Display(Name = "I am looking for a different kind of work")] ChangingWork
}

public enum WorkUrgency
{
    [Display(Name = "I need income now")] Immediate,
    [Display(Name = "I need work in the next few weeks")] Soon,
    [Display(Name = "I am exploring options")] Exploring
}
