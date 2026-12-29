using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CommonUnderstanding.Services.News;

public sealed record WorldEventsEdition(DateTimeOffset GeneratedAt, IReadOnlyList<WorldEventCard> Events,
    WorldEventsProgress? Progress = null, EditorialReview? EditorialReview = null);
public sealed record EditorialReview(DateTimeOffset ReviewedAt, IReadOnlyList<EditorialHighlight> Highlights);
public sealed record EditorialHighlight(string Label, IReadOnlyList<EditorialReference> Links);
public sealed record EditorialReference(string StoryId, string UrlHash);
public sealed record WorldEventsListing(DateTimeOffset GeneratedAt, DateTimeOffset? LatestPublishedAt,
    int Total, int Recent, string Query, int Page, int Pages, int Matches, IReadOnlyList<WorldEventCard> Events,
    int Indexed = 0);
public sealed record WorldEventsProgress(int SourceTarget, int ApprovedSources, int CollectingSources,
    int Reports, int NotClearedForAi, int WaitingForAi, int Drafts, int OtherAiAttempts,
    int NotInEdition, IReadOnlyList<WorldEventsSourceProgress> Sources, WorldEventsDigestProgress? Digest = null,
    decimal? ReservedUsd = null, int? Syntheses = null, int? SuggestedPairs = null, int? DaysObserved = null,
    IReadOnlyList<IndexedCoverage>? Discovery = null, IReadOnlyList<IndexedTopic>? Attention = null,
    IReadOnlyList<BriefingTrend>? BriefingTrends = null, BriefingCoverage? BriefingCoverage = null,
    int? ClaimChecksAwaitingReview = null);
public sealed record BriefingCoverage(bool PartialBaseline, IReadOnlyList<BriefingWindow> Windows,
    int ActiveSubstantiveDigests, int CurrentDrafts, int ExportedReviewedSummaryCards);
public sealed record BriefingWindow(bool Complete, bool ComparableToRecent, int ActiveDomains, int IndexedReferences);
public sealed record BriefingTrend(string Topic, int Recent, double? Baseline, int Windows, string Direction);
public sealed record IndexedTopic(string Topic, int Recent, int Prior);
public sealed record IndexedCoverage(string Domain, string Region, int References, DateTimeOffset LastSeen);
public sealed record WorldEventsDigestProgress(int HeadlineOnly, int Excerpt, int Undated,
    IReadOnlyList<WorldEventsTopicProgress> Topics);
public sealed record WorldEventsTopicProgress(string Topic, int RecentOutlets, int PriorOutlets);
public sealed record WorldEventsSourceProgress(string Outlet, int Reports, int Failures,
    DateTimeOffset? LastSuccess, DateTimeOffset? NextCheck);
public sealed record WorldEventCard(string Title, IReadOnlyList<WorldEventSource> Sources,
    string? ReviewedQuestion, string? ReviewedSummary, string? ReviewedAiSummary = null,
    IReadOnlyList<WorldEventProposition>? Propositions = null, string? Id = null,
    string Mode = "reviewed", DateTimeOffset? PublishedAt = null, DateTimeOffset? IndexedAt = null)
{
    public string StoryId => Id ?? "source-" + Convert.ToHexStringLower(
        SHA256.HashData(Encoding.UTF8.GetBytes(Sources[0].Url.AbsoluteUri)));
}
public sealed record WorldEventProposition(string Text, string Kind, int SourceIndex,
    IReadOnlyList<int>? DependsOn = null, int? GraphNodeId = null, string? MappingReason = null);
public sealed record WorldEventSource(string Outlet, string Headline, Uri Url, string Credit, Uri LicenseUrl);

public sealed class WorldEventsSnapshot(IConfiguration configuration, IWebHostEnvironment environment,
    ILogger<WorldEventsSnapshot> logger)
{
    private const int MaxLength = 8 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<WorldEventsEdition?> ReadAsync(CancellationToken cancellationToken)
    {
        var path = configuration["WorldEvents:SnapshotPath"];
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            logger.LogWarning("World Events requires an absolute private snapshot path.");
            return null;
        }

        var relative = Path.GetRelativePath(environment.WebRootPath, path);
        if (!Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            logger.LogWarning("World Events cannot read a snapshot from the public web root.");
            return null;
        }

        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length is 0 or > MaxLength)
            {
                throw new InvalidDataException("Invalid snapshot size.");
            }

            var bytes = new byte[(int)stream.Length];
            await stream.ReadExactlyAsync(bytes, cancellationToken);
            var edition = JsonSerializer.Deserialize<WorldEventsEdition>(bytes, JsonOptions);
            if (edition?.Events is null || edition.GeneratedAt == default || edition.Events.Count > 2000 ||
                edition.Events.Any(card => card is null || string.IsNullOrWhiteSpace(card.Title) ||
                    card.Sources is null || card.Sources.Count is 0 or > 30 ||
                    card.Sources.Any(source => source is null || string.IsNullOrWhiteSpace(source.Outlet) ||
                        string.IsNullOrWhiteSpace(source.Headline) || string.IsNullOrWhiteSpace(source.Credit) ||
                        !IsHttpsLink(source.Url) || !IsHttpsLink(source.LicenseUrl)) || !ValidPropositions(card)))
            {
                throw new InvalidDataException("Invalid snapshot fields.");
            }

            return edition;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning("World Events snapshot unavailable ({FailureType}).", exception.GetType().Name);
            return null;
        }

    }

    private static bool IsHttpsLink(Uri? value) => value is { IsAbsoluteUri: true } &&
        value.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(value.Host) && string.IsNullOrEmpty(value.UserInfo);

    private static bool ValidPropositions(WorldEventCard card) => card.Propositions is not { } propositions ||
        propositions.Count <= 30 && propositions.Select((p, index) => p is not null &&
            !string.IsNullOrWhiteSpace(p.Text) && p.Kind is "Claim" or "Evidence" or "Assumption" or "Conclusion" &&
            p.SourceIndex >= 1 && p.SourceIndex <= card.Sources.Count &&
            (p.DependsOn is null || p.DependsOn.All(number => number >= 1 && number <= index)) &&
            (p.GraphNodeId is null || p.GraphNodeId > 0 && !string.IsNullOrWhiteSpace(p.MappingReason))).All(valid => valid);
}
