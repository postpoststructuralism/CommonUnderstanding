using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CommonUnderstanding.Services.News;

public sealed record BriefingMatch(WorldEventCard Story, string Reason);
public sealed record BriefingHighlightLink(WorldEventCard Story, WorldEventSource Source);
public sealed record BriefingHighlight(string Label, IReadOnlyList<BriefingHighlightLink> Links);
public sealed record BriefingPage(DateTimeOffset GeneratedAt, int ArticleCount,
    IReadOnlyList<BriefingDevelopment> Developments, IReadOnlyList<BriefingTrend> Trends,
    BriefingPreferences Preferences, IReadOnlyList<BriefingMatch> Personal,
    WorldEventCard? Question, IReadOnlyList<BriefingHighlight> Highlights, DateTimeOffset? EditorialReviewedAt,
    int CoverageDomains, bool InitialCoverageBaseline, int RecentReviewed, int RecentIndexed, int RecentDirect)
{
    public static BriefingPage Create(WorldEventsEdition edition, BriefingPreferences preferences, DateTimeOffset? now = null)
    {
        var developments = WorldBriefing.Build(edition);
        var trends = (edition.Progress?.BriefingTrends ?? [])
            .Where(t => t is { Windows: >= 2, Recent: >= 0, Baseline: > 0, Direction: "rising" or "falling" }
                && !string.IsNullOrWhiteSpace(t.Topic))
            .OrderByDescending(t => Math.Abs(t.Recent - t.Baseline!.Value)).Take(3).ToArray();
        var candidates = edition.Events.Where(story => (story.PublishedAt ?? story.IndexedAt) is { } at &&
                at <= edition.GeneratedAt && edition.GeneratedAt - at <= TimeSpan.FromDays(1))
            .OrderByDescending(story => story.PublishedAt ?? story.IndexedAt).ToArray();
        var personal = new List<BriefingMatch>();
        var terms = Phrases(preferences.Expertise, "Your expertise")
            .Concat(Phrases(preferences.Interests, "You follow")).ToArray();
        if (terms.Length > 0)
        {
            var matches = candidates.Select(story =>
            {
                var text = story.Mode == "indexed"
                    ? $"{story.Title} {string.Join(' ', story.Sources.Select(source => source.Url.AbsolutePath))}"
                    : $"{story.Title} {string.Join(' ', story.Sources.Select(s => $"{s.Outlet} {s.Headline}"))} " +
                      $"{story.ReviewedSummary} {story.ReviewedAiSummary} " +
                      string.Join(' ', story.Propositions?.Select(proposition => proposition.Text) ?? []);
                var reason = terms.FirstOrDefault(term => CultureInfo.InvariantCulture.CompareInfo.IndexOf(
                    text, term.Text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0).Reason;
                return (Story: story, Reason: reason);
            }).ToArray();
            personal.AddRange(matches.Where(item => item.Reason != null).DistinctBy(item => item.Reason)
                .Take(3).Select(item => new BriefingMatch(item.Story, item.Reason!)));
            if (personal.Count > 0 && matches.FirstOrDefault(item => item.Reason == null).Story is { } outside)
                personal.Add(new BriefingMatch(outside, "Outside your selected topics"));
        }
        var question = developments.Select(item => item.Story).FirstOrDefault(story => story.Propositions?.Count > 0);
        var recentReviewed = edition.Events.Count(story => story.Mode == "reviewed" && story.PublishedAt is { } published &&
            published <= edition.GeneratedAt && edition.GeneratedAt - published <= TimeSpan.FromDays(1));
        var indexed = candidates.Where(story => story.Mode == "indexed" && story.IndexedAt is not null).ToArray();
        var (highlights, reviewedAt) = SelectHighlights(edition, candidates, now ?? edition.GeneratedAt);
        var comparableWindows = edition.Progress?.BriefingCoverage?.Windows.Count(window => window.ComparableToRecent) ?? 0;
        var initialBaseline = edition.Progress?.BriefingCoverage?.PartialBaseline ?? true;
        return new(edition.GeneratedAt, edition.Events.Count, developments, trends, preferences, personal,
            question, highlights, reviewedAt, indexed.Select(story => story.Sources[0].Outlet)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count(), initialBaseline || comparableWindows == 0,
            recentReviewed, indexed.Length, candidates.Count(story => story.Mode == "source"));
    }

    private static (IReadOnlyList<BriefingHighlight>, DateTimeOffset?) SelectHighlights(
        WorldEventsEdition edition, IReadOnlyList<WorldEventCard> candidates, DateTimeOffset now)
    {
        if (edition.EditorialReview is not { Highlights.Count: <= 5 } review ||
            review.ReviewedAt > edition.GeneratedAt || now - review.ReviewedAt > TimeSpan.FromHours(3))
            return ([], null);

        var stories = candidates.Where(story => now - (story.PublishedAt ?? story.IndexedAt) <= TimeSpan.FromDays(1))
            .ToLookup(story => story.StoryId, StringComparer.Ordinal);
        var selected = new List<BriefingHighlight>();
        var usedUrls = new HashSet<Uri>();
        var usedLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var highlight in review.Highlights)
        {
            if (highlight is not { Label.Length: >= 4 and <= 110, Links.Count: >= 1 and <= 4 } ||
                string.IsNullOrWhiteSpace(highlight.Label) || usedLabels.Contains(highlight.Label)) continue;
            var links = new List<BriefingHighlightLink>();
            foreach (var reference in highlight.Links)
            {
                if (reference is not { StoryId.Length: > 0, UrlHash.Length: 64 }) break;
                var link = stories[reference.StoryId].SelectMany(story => story.Sources.Select(source =>
                        new BriefingHighlightLink(story, source)))
                    .FirstOrDefault(item => Convert.ToHexStringLower(SHA256.HashData(
                        Encoding.UTF8.GetBytes(item.Source.Url.OriginalString))) == reference.UrlHash);
                if (link is null || usedUrls.Contains(link.Source.Url) || links.Any(item => item.Source.Url == link.Source.Url)) break;
                links.Add(link);
            }
            if (links.Count != highlight.Links.Count) continue;
            usedLabels.Add(highlight.Label);
            usedUrls.UnionWith(links.Select(item => item.Source.Url));
            selected.Add(new(highlight.Label, links));
        }
        return (selected, review.ReviewedAt);
    }

    private static IEnumerable<(string Text, string Reason)> Phrases(string value, string prefix) =>
        value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(term => term.Length >= 2).Distinct(StringComparer.OrdinalIgnoreCase).Take(10)
            .Select(term => (term, $"{prefix}: {term}"));
}
