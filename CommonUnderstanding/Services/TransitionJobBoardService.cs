using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using CommonUnderstanding.Models.CommunityAction;
using Microsoft.Extensions.Caching.Memory;

namespace CommonUnderstanding.Services;

public sealed class TransitionJobBoardService(IHttpClientFactory clients, IMemoryCache cache,
    TimeProvider clock, ILogger<TransitionJobBoardService> logger)
{
    private const int PageSize = 20;
    private const int MaxFeedBytes = 8 * 1024 * 1024;
    private static readonly Feed[] Feeds =
    [
        new("Arbeitnow (Europe)", "Europe, primarily Germany", "https://www.arbeitnow.com/api/job-board-api", FeedFormat.Arbeitnow),
        new("Arbeitnow (UK)", "United Kingdom", "https://www.arbeitnow.co.uk/api/job-board-api", FeedFormat.Arbeitnow),
        new("Remote OK", "Remote", "https://remoteok.com/api", FeedFormat.RemoteOk),
        new("Jobicy", "Remote", "https://jobicy.com/api/jobs?count=100", FeedFormat.Jobicy),
        new("We Work Remotely", "Remote", "https://weworkremotely.com/remote-jobs.rss", FeedFormat.Wwr),
        new("Himalayas", "Remote", "https://himalayas.app/jobs/api?limit=20", FeedFormat.Himalayas)
    ];

    private readonly SemaphoreSlim _refresh = new(1, 1);

    public async Task<TransitionJobBoard> BrowseAsync(TransitionJobFilters filters, CancellationToken ct)
    {
        var (matches, sources) = await FindAsync(filters, ct);
        var pageCount = Math.Max(1, (matches.Count + PageSize - 1) / PageSize);
        var page = Math.Clamp(filters.PageNumber, 1, pageCount);
        return new(new() { Keyword = filters.Keyword, Location = filters.Location, RemoteOnly = filters.RemoteOnly, PageNumber = page },
            matches.Skip((page - 1) * PageSize).Take(PageSize).ToList(), sources, matches.Count, pageCount);
    }

    public async Task<(IReadOnlyList<TransitionJob> Jobs, IReadOnlyList<TransitionJobFeedStatus> Sources)> FindAdviceCandidatesAsync(
        WorkProfile profile, CancellationToken ct)
    {
        var (jobs, sources) = await FindAsync(new() { RemoteOnly = profile.RemoteOnly }, ct);
        var terms = Words(profile.Strengths + " " + profile.Needs);
        var location = profile.Location?.Trim();
        return (jobs.Where(job => job.Remote || string.IsNullOrEmpty(location) || Contains(job.Location, location))
            .OrderByDescending(job => Words(job.Title).Count(terms.Contains))
            .Take(30).ToList(), sources);
    }

    private static HashSet<string> Words(string value) => Regex.Matches(value, @"[\p{L}\p{N}]{3,}")
        .Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private async Task<(List<TransitionJob> Jobs, List<TransitionJobFeedStatus> Sources)> FindAsync(
        TransitionJobFilters filters, CancellationToken ct)
    {
        await _refresh.WaitAsync(ct);
        FeedResult[] results;
        try
        {
            results = await Task.WhenAll(Feeds.Select(feed => ReadFeedAsync(feed, ct)));
        }
        finally
        {
            _refresh.Release();
        }

        var now = clock.GetUtcNow();
        var keywords = filters.Keyword?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        var location = filters.Location?.Trim();
        var matches = results.SelectMany(result => result.Jobs)
            .Where(job => job.PostedAt >= now.AddDays(-30) && job.PostedAt <= now &&
                (job.ExpiresAt is null || job.ExpiresAt > now) && (!filters.RemoteOnly || job.Remote) &&
                keywords.All(term => Contains(job.Title, term) || Contains(job.Employer, term)) &&
                (string.IsNullOrEmpty(location) || Contains(job.Location, location)))
            .OrderByDescending(job => job.PostedAt)
            .ThenByDescending(job => job.ApplyLink is not null)
            .ThenBy(job => job.SourceLink.AbsoluteUri, StringComparer.Ordinal)
            .DistinctBy(JobKey)
            .ToList();
        return (matches, results.Select(result => result.Status).ToList());
    }

    private async Task<FeedResult> ReadFeedAsync(Feed feed, CancellationToken ct)
    {
        if (cache.TryGetValue<FeedResult>(feed, out var cached) && cached is not null)
            return cached;

        using var client = clients.CreateClient(nameof(TransitionJobBoardService));
        FeedResult result;
        var retryAfter = TimeSpan.FromMinutes(5);
        try
        {
            using var response = await client.GetAsync(feed.Endpoint, ct);
            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && response.Headers.RetryAfter is { } retry)
            {
                var requested = retry.Delta ?? retry.Date - clock.GetUtcNow();
                if (requested > retryAfter)
                    retryAfter = requested.Value;
            }
            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            var jobs = feed.Format == FeedFormat.Wwr ? ReadRss(bytes, feed) : ReadJson(bytes, feed);
            result = new(new(feed.Name, feed.Coverage, clock.GetUtcNow(), true), jobs);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or OperationCanceledException or JsonException or XmlException or InvalidDataException)
        {
            logger.LogWarning("Job feed {Source} unavailable ({ErrorType}, HTTP {Status}).",
                feed.Name, ex.GetType().Name, (ex as HttpRequestException)?.StatusCode);
            result = new(new(feed.Name, feed.Coverage, clock.GetUtcNow(), false), []);
        }

        cache.Set(feed, result, result.Status.Available ? TimeSpan.FromHours(1) : retryAfter);
        return result;
    }

    private static List<TransitionJob> ReadJson(byte[] bytes, Feed feed)
    {
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        var entries = feed.Format switch
        {
            FeedFormat.RemoteOk => root,
            FeedFormat.Arbeitnow => Field(root, "data"),
            _ => Field(root, "jobs")
        };
        if (entries.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Expected a jobs array.");

        var jobs = new List<TransitionJob>();
        var rows = entries.EnumerateArray().Where(row => Text(row, "legal") is null).Take(300).ToList();
        foreach (var row in rows)
        {
            var job = feed.Format switch
            {
                FeedFormat.Arbeitnow => Job(feed, Text(row, "title"), Text(row, "company_name"),
                    Text(row, "location"), Field(row, "remote").ValueKind == JsonValueKind.True,
                    Date(Field(row, "created_at")), null, Text(row, "url")),
                FeedFormat.RemoteOk => Job(feed, Text(row, "position"), Text(row, "company"),
                    Text(row, "location"), true, Date(Field(row, "epoch")), null, Text(row, "url")),
                FeedFormat.Jobicy => Job(feed, Text(row, "jobTitle"), Text(row, "companyName"),
                    Text(row, "jobGeo"), true, Date(Field(row, "pubDate")), Date(Field(row, "expiryDate")), Text(row, "url")),
                FeedFormat.Himalayas => Job(feed, Text(row, "title"), Text(row, "companyName"),
                    Places(Field(row, "locationRestrictions")), true, Date(Field(row, "pubDate")),
                    Date(Field(row, "expiryDate")), Text(row, "guid"), Text(row, "applicationLink")),
                _ => null
            };
            if (job is not null)
                jobs.Add(job);
        }
        if (rows.Count > 0 && jobs.Count == 0)
            throw new InvalidDataException("The feed contained no readable jobs.");
        return jobs;
    }

    private static List<TransitionJob> ReadRss(byte[] bytes, Feed feed)
    {
        using var stream = new MemoryStream(bytes);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = MaxFeedBytes
        });
        var channel = XDocument.Load(reader).Root?.Element("channel") ?? throw new InvalidDataException("Expected RSS channel.");
        var jobs = new List<TransitionJob>();
        var rows = channel.Elements("item").Take(100).ToList();
        foreach (var item in rows)
        {
            var title = (string?)item.Element("title");
            var separator = title?.IndexOf(": ", StringComparison.Ordinal) ?? -1;
            var job = Job(feed, separator > 0 ? title![(separator + 2)..] : title,
                separator > 0 ? title![..separator] : null, (string?)item.Element("region"), true,
                Date((string?)item.Element("pubDate")), Date((string?)item.Element("expires_at")), (string?)item.Element("link"));
            if (job is not null)
                jobs.Add(job);
        }
        if (rows.Count > 0 && jobs.Count == 0)
            throw new InvalidDataException("The feed contained no readable jobs.");
        return jobs;
    }

    private static TransitionJob? Job(Feed feed, string? title, string? employer, string? location,
        bool remote, DateTimeOffset? posted, DateTimeOffset? expires, string? source, string? apply = null)
    {
        var sourceLink = HttpsLink(source);
        if (sourceLink is null || !string.Equals(sourceLink.Host, new Uri(feed.Endpoint).Host, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(title) || posted is null)
            return null;
        return new(title.Trim(), string.IsNullOrWhiteSpace(employer) ? null : employer.Trim(),
            string.IsNullOrWhiteSpace(location) ? null : location.Trim(),
            remote, posted.Value, expires, feed.Name, sourceLink, HttpsLink(apply));
    }

    private static Uri? HttpsLink(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo) ? uri : null;

    private static string JobKey(TransitionJob job) => string.IsNullOrWhiteSpace(job.Employer)
        ? job.SourceLink.GetLeftPart(UriPartial.Path).ToUpperInvariant()
        : string.Join('\n', new[] { job.Title, job.Employer, job.Location ?? "", job.Remote.ToString() }
            .Select(value => string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant()));

    private static bool Contains(string? value, string term) => value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    private static JsonElement Field(JsonElement row, string field) =>
        row.ValueKind == JsonValueKind.Object && row.TryGetProperty(field, out var value) ? value : default;

    private static string? Text(JsonElement row, string field) =>
        Field(row, field) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static string? Places(JsonElement value) => value.ValueKind == JsonValueKind.Array
        ? string.Join(", ", value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString())) : null;

    private static DateTimeOffset? Date(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt64(out var seconds) && seconds is > 0 and <= 253402300799 =>
            DateTimeOffset.FromUnixTimeSeconds(seconds),
        JsonValueKind.String => Date(value.GetString()),
        _ => null
    };

    private static DateTimeOffset? Date(string? value) => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal, out var date) ? date : null;

    public static void ConfigureClient(HttpClient client)
    {
        client.Timeout = TimeSpan.FromSeconds(10);
        client.MaxResponseContentBufferSize = MaxFeedBytes;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CommonUnderstanding-CommunityAction/1.0");
    }

    private enum FeedFormat { Arbeitnow, RemoteOk, Jobicy, Wwr, Himalayas }
    private sealed record Feed(string Name, string Coverage, string Endpoint, FeedFormat Format);
    private sealed record FeedResult(TransitionJobFeedStatus Status, IReadOnlyList<TransitionJob> Jobs);
}
