using System.ComponentModel.DataAnnotations;

namespace CommonUnderstanding.Models.CommunityAction;

public sealed class TransitionJobFilters
{
    [StringLength(120)] public string? Keyword { get; set; }
    [StringLength(120)] public string? Location { get; set; }
    public bool RemoteOnly { get; set; }
    [Range(1, int.MaxValue)] public int PageNumber { get; set; } = 1;
}

public sealed record TransitionJob(string Title, string? Employer, string? Location, bool Remote,
    DateTimeOffset PostedAt, DateTimeOffset? ExpiresAt, string Source, Uri SourceLink, Uri? ApplyLink);

public sealed record TransitionJobFeedStatus(string Source, string Coverage, DateTimeOffset? CheckedAt, bool Available);

public sealed record TransitionJobBoard(TransitionJobFilters Filters, IReadOnlyList<TransitionJob> Jobs,
    IReadOnlyList<TransitionJobFeedStatus> Sources, int MatchCount, int PageCount);

public sealed class WorkProfile
{
    [Required, StringLength(500)] public string Strengths { get; set; } = "";
    [Required, StringLength(500)] public string Needs { get; set; } = "";
    [Required, EnumDataType(typeof(WorkUrgency))] public WorkUrgency? Urgency { get; set; }
    [StringLength(500)] public string? DevelopmentGoals { get; set; }
    [StringLength(120)] public string? Location { get; set; }
    public bool RemoteOnly { get; set; }
    public bool Consent { get; set; }

    public static WorkProfile FromIntake(TransitionIntake intake) => new()
    {
        Strengths = intake.Skills,
        Needs = intake.Interests ?? "",
        Urgency = intake.Urgency,
        Location = intake.Location,
        RemoteOnly = intake.Remote
    };
}

public sealed record JobLead(TransitionJob Job, string Why, string Check);
public sealed record EconomyPath(EconomyCatalog.ProfessionModel Role, string Why, string FirstStep);
public sealed record TransitionAdvice(string ProfileSummary, string NextStep, IReadOnlyList<JobLead> Jobs,
    IReadOnlyList<EconomyPath> Economy, IReadOnlyList<TransitionJobFeedStatus> Sources);

public sealed record TransitionPlan(TransitionIntake Intake, TransitionAdvice? Advice = null, string? AdviceError = null,
    WorkProfile? ReviewedProfile = null);
