using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.Search.Documents;
using Azure.Search.Documents.Models;
using System.Text.Json;

namespace CommonUnderstanding.Services.Social;

public interface IPublicArgumentSearch
{
    bool IsEnabled { get; }
    Task<IReadOnlyList<Guid>> FindCandidatesAsync(string text, CancellationToken ct);
}

public sealed class AzurePublicArgumentSearch : IPublicArgumentSearch
{
    private const int CandidateLimit = 25;
    private readonly SearchClient? _client;
    private readonly LocalEmbeddingGenerator _embeddings;

    public AzurePublicArgumentSearch(IConfiguration configuration, TokenCredential credential, LocalEmbeddingGenerator embeddings)
    {
        _embeddings = embeddings;
        var endpointValue = configuration["PublicArgumentSearch:Endpoint"] ?? configuration["AzureAISearch:Endpoint"];
        if (configuration.GetValue<bool?>("PublicArgumentSearch:Enabled") == false
            || string.IsNullOrWhiteSpace(endpointValue))
            return;

        if (!Uri.TryCreate(endpointValue, UriKind.Absolute, out var endpoint)
            || endpoint.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("The configured public argument Search endpoint must be an absolute HTTPS URL.");

        _client = new SearchClient(endpoint, "public-social-arguments", credential);
    }

    public bool IsEnabled => _client is not null;

    public async Task<IReadOnlyList<Guid>> FindCandidatesAsync(string text, CancellationToken ct)
    {
        var client = _client ?? throw new InvalidOperationException("Public argument search is disabled.");
        var embeddings = await _embeddings.GenerateAsync([text], cancellationToken: ct);
        var vector = embeddings[0].Vector;
        if (!vector.Span.ContainsAnyExcept(0f))
            return [];

        var options = new SearchOptions { Size = CandidateLimit, VectorSearch = new VectorSearchOptions() };
        options.Select.Add("id");
        options.VectorSearch.Queries.Add(new VectorizedQuery(vector)
        {
            KNearestNeighborsCount = CandidateLimit,
            Fields = { "embedding" }
        });

        var response = await client.SearchAsync<SearchDocument>(options, ct);
        var ids = new List<Guid>();
        await foreach (var hit in response.Value.GetResultsAsync().WithCancellation(ct))
        {
            if (hit.Document.TryGetValue("id", out var value) && value is string key && Guid.TryParse(key, out var id))
                ids.Add(id);
        }

        return ids;
    }
}

public sealed record RelatedPublicArgument(Guid Id, string Heading);

public sealed record RelatedPublicArgumentsResult(IReadOnlyList<RelatedPublicArgument> Arguments, bool Unavailable = false);

public interface IPublicArgumentFeed
{
    Task<IReadOnlyList<RelatedPublicArgument>> GetCurrentAsync(CancellationToken ct);
}

public sealed class AzurePublicArgumentFeed : IPublicArgumentFeed
{
    private const int MaxResponseBytes = 2 * 1024 * 1024;
    private const string DefaultPublicFeedUrl = "https://common-understanding-v2.azurewebsites.net/api/feed?sort=recent&limit=100";
    private readonly HttpClient _httpClient;
    private readonly Uri _feedUri;

    public AzurePublicArgumentFeed(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        if (!Uri.TryCreate(configuration["PublicArgumentSearch:PublicFeedUrl"] ?? DefaultPublicFeedUrl, UriKind.Absolute, out _feedUri)
            || _feedUri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("The public argument feed URL must be an absolute HTTPS URL.");
    }

    public async Task<IReadOnlyList<RelatedPublicArgument>> GetCurrentAsync(CancellationToken ct)
    {
        using var response = await _httpClient.GetAsync(_feedUri, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxResponseBytes)
            throw new InvalidDataException("The public argument feed exceeded its 2 MiB response limit.");

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var body = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            if (body.Length + read > MaxResponseBytes)
                throw new InvalidDataException("The public argument feed exceeded its 2 MiB response limit.");
            body.Write(buffer, 0, read);
        }

        var feed = JsonSerializer.Deserialize<PublicFeedResponse>(body.ToArray(), JsonSerializerOptions.Web)
            ?? throw new JsonException("The public argument feed response was empty.");
        if (feed.Items is null || feed.Items.Count > 100)
            throw new JsonException("The public argument feed response did not contain a bounded items list.");

        return feed.Items
            .Where(item => item.Id != Guid.Empty)
            .Select(item => new RelatedPublicArgument(item.Id,
                string.IsNullOrWhiteSpace(item.ClaimText) ? item.Title : item.ClaimText))
            .ToArray();
    }

    private sealed record PublicFeedResponse(List<PublicFeedItem>? Items);
    private sealed record PublicFeedItem(Guid Id, string Title, string? ClaimText);
}

public sealed class RelatedPublicArgumentsService(
    IPublicArgumentSearch search,
    IPublicArgumentFeed feed,
    ILogger<RelatedPublicArgumentsService> logger)
{
    private const int MaxCandidateCount = 25;

    public async Task<RelatedPublicArgumentsResult?> FindAsync(string text, Guid? sourceId, CancellationToken ct)
    {
        if (!search.IsEnabled)
            return null;
        if (string.IsNullOrWhiteSpace(text))
            return new([]);

        IReadOnlyList<Guid> candidates;
        using var searchTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        searchTimeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            candidates = await search.FindCandidatesAsync(text, searchTimeout.Token);
        }
        catch (Exception ex) when (ex is RequestFailedException or AuthenticationFailedException
            or HttpRequestException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not retrieve related public argument candidates.");
            return new([], Unavailable: true);
        }

        var rankedIds = candidates.Where(id => id != sourceId).Distinct().Take(MaxCandidateCount).ToArray();
        if (rankedIds.Length == 0)
            return new([]);

        // Search is a snapshot, so hydrate only from the live public feed.
        IReadOnlyList<RelatedPublicArgument> currentArguments;
        using var feedTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        feedTimeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            currentArguments = await feed.GetCurrentAsync(feedTimeout.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException
            || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not verify related public arguments against the current public feed.");
            return new([], Unavailable: true);
        }

        var visible = currentArguments
            .GroupBy(argument => argument.Id)
            .ToDictionary(group => group.Key, group => group.First());

        return new(rankedIds.Where(visible.ContainsKey).Take(5).Select(id => visible[id]).ToArray());
    }
}
