using System.Text.RegularExpressions;

namespace CommonUnderstanding.Services.News;

public sealed record BriefingDevelopment(WorldEventCard Story, string Summary, string Uncertainty,
    IReadOnlyList<string> Topics, string SummaryKind)
{
    public string Reasoning { get; init; } = string.Empty;
}

public static class WorldBriefing
{
    private static readonly string[] Topics = ["Governance", "Economy", "Science", "Health", "Environment",
        "Conflict", "Infrastructure", "Education", "Society", "Technology", "Transport", "Aviation", "Climate",
        "Trade", "Energy", "Elections", "Migration", "Diplomacy", "Agriculture", "Security"];

    public static IReadOnlyList<BriefingDevelopment> Build(WorldEventsEdition edition) => edition.Events
        .Where(story => story.Mode == "reviewed" && story.Sources.Count > 0 &&
            story.PublishedAt is { } published && published <= edition.GeneratedAt &&
            edition.GeneratedAt - published <= TimeSpan.FromDays(1))
        .OrderByDescending(story => story.PublishedAt)
        .DistinctBy(story => story.StoryId)
        .Select(Project)
        .OfType<BriefingDevelopment>()
        .Take(5)
        .ToArray();

    private static BriefingDevelopment? Project(WorldEventCard story)
    {
        var points = story.Propositions ?? [];
        // The snapshot numbers both sources and propositions from one, with premises first.
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (point.SourceIndex < 1 || point.SourceIndex > story.Sources.Count ||
                point.DependsOn?.Any(n => n < 1 || n > i) == true)
                return null;
        }

        bool IsAccount(string? text) => !string.IsNullOrWhiteSpace(text) &&
            !text.Trim().Equals(story.Title.Trim(), StringComparison.OrdinalIgnoreCase) &&
            !story.Sources.Any(source => text.Trim().Equals(source.Headline.Trim(), StringComparison.OrdinalIgnoreCase));

        var account = IsAccount(story.ReviewedSummary) ? story.ReviewedSummary :
            IsAccount(story.ReviewedAiSummary) ? story.ReviewedAiSummary : null;
        var summaryKind = account is null ? "Reviewed proposition" :
            string.Equals(account, story.ReviewedAiSummary, StringComparison.Ordinal)
                ? "Agent-assisted synthesis · human reviewed" : "Editorially reviewed account";
        var sources = story.Sources;
        if (account is null)
        {
            var report = points.FirstOrDefault(p => p.Kind == "Claim" && IsAccount(p.Text))
                ?? points.FirstOrDefault(p => p.Kind == "Evidence" && IsAccount(p.Text));
            if (report is null) return null;
            account = report.Text;
            sources = [story.Sources[report.SourceIndex - 1]];
        }

        var attribution = string.Join(", ", sources.Select(s => s.Outlet).Distinct(StringComparer.OrdinalIgnoreCase));
        var uncertainty = !string.IsNullOrWhiteSpace(story.ReviewedQuestion) ? story.ReviewedQuestion.Trim() :
            sources.Count == 1 ? "This account cites one report. What would independently confirm it?" :
            "These reports may share an origin. Which details have independent support?";
        var words = Regex.Split(account, @"[^\p{L}]+").ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new(story, $"Reporting: {attribution} — {account.Trim()}", uncertainty,
            Topics.Where(words.Contains).ToArray(), summaryKind)
        {
            Reasoning = Inspect(points)
        };
    }

    private static string Inspect(IReadOnlyList<WorldEventProposition> points)
    {
        var conclusion = points.LastOrDefault(p => p.Kind == "Conclusion");
        if (conclusion is null)
            return points.Count == 0 ? "This review does not map individual claims to evidence." :
                "No conclusion is mapped. Evidence that a statement was made does not establish that it is true.";

        var premises = new HashSet<int>(conclusion.DependsOn ?? []);
        for (var n = points.Count; n > 0; n--)
            if (premises.Contains(n) && points[n - 1].DependsOn is { } dependencies)
                premises.UnionWith(dependencies);

        var evidence = premises.Where(n => points[n - 1].Kind == "Evidence").Order().ToArray();
        var assumption = premises.Where(n => points[n - 1].Kind == "Assumption").Order().FirstOrDefault();
        var support = evidence.Length == 0 ? "No evidence is linked to this conclusion." :
            $"Linked evidence: {string.Join(", ", evidence.Select(n => $"#{n}"))}.";
        var gap = assumption == 0 ? "What other premises would be needed?" :
            $"Assumption to check (#{assumption}): {points[assumption - 1].Text}";
        return $"Conclusion under review: {conclusion.Text} {support} {gap}";
    }
}
