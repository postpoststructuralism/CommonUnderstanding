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

public sealed record TransitionAdvice(IReadOnlyList<string> NextSteps, IReadOnlyList<string> SearchTerms);

public sealed record TransitionPlan(TransitionIntake Intake, TransitionAdvice? Advice = null, string? AdviceError = null);
