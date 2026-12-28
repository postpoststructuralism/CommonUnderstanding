using Azure.Core;
using Azure.Search.Documents;
using Azure.Search.Documents.Indexes;
using Azure.Search.Documents.Indexes.Models;
using Azure.Search.Documents.Models;
using CommonUnderstanding.Models;

namespace CommonUnderstanding.Services;

public interface IReferenceFrameworkSearchIndex
{
    bool IsEnabled { get; }

    Task IndexFrameworkAsync(
        Guid frameworkId,
        IReadOnlyCollection<ReferenceProposition> propositions,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>?> FindCandidatePropositionsAsync(
        Guid frameworkId,
        float[] queryEmbedding,
        int candidateLimit,
        CancellationToken cancellationToken = default);
}

public sealed class AzureReferenceFrameworkSearchIndex : IReferenceFrameworkSearchIndex
{
    private const string IndexName = "reference-framework-propositions";
    private const string VectorProfileName = "reference-vector-profile";
    private const string AlgorithmName = "reference-hnsw";
    private const int VectorDimensions = 256;

    private readonly SearchIndexClient? _indexClient;
    private readonly SearchClient? _searchClient;
    private readonly ILogger<AzureReferenceFrameworkSearchIndex> _logger;
    private readonly SemaphoreSlim _indexLock = new(1, 1);
    private volatile bool _indexReady;

    public AzureReferenceFrameworkSearchIndex(
        IConfiguration configuration,
        TokenCredential credential,
        ILogger<AzureReferenceFrameworkSearchIndex> logger)
    {
        _logger = logger;
        var endpoint = configuration["AzureAISearch:Endpoint"];
        if (string.IsNullOrWhiteSpace(endpoint))
            return;

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var serviceUri)
            || serviceUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("AzureAISearch:Endpoint must be an absolute HTTPS URL.");
        }

        _indexClient = new SearchIndexClient(serviceUri, credential);
        _searchClient = new SearchClient(serviceUri, IndexName, credential);
    }

    public bool IsEnabled => _indexClient is not null && _searchClient is not null;

    public async Task IndexFrameworkAsync(
        Guid frameworkId,
        IReadOnlyCollection<ReferenceProposition> propositions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(propositions);
        var searchClient = _searchClient
            ?? throw new InvalidOperationException("Azure AI Search is not configured for this application.");
        await EnsureIndexAsync(cancellationToken);

        var invalidEmbeddingCount = propositions.Count(proposition =>
            proposition.Embedding is not null && proposition.Embedding.Length != VectorDimensions);
        if (invalidEmbeddingCount > 0)
            throw new InvalidOperationException(
                $"{invalidEmbeddingCount} reference proposition embedding(s) do not have {VectorDimensions} dimensions.");

        var documents = propositions
            .Where(proposition => proposition.Embedding is not null)
            .Select(proposition => new SearchDocument
            {
                ["id"] = proposition.Id.ToString("N"),
                ["frameworkId"] = frameworkId.ToString("N"),
                ["propositionId"] = proposition.Id.ToString("D"),
                ["text"] = proposition.Text,
                ["embedding"] = proposition.Embedding!
            })
            .ToList();

        foreach (var batch in documents.Chunk(500))
        {
            var response = await searchClient.IndexDocumentsAsync(
                IndexDocumentsBatch.Upload(batch),
                cancellationToken: cancellationToken);
            var failedResults = response.Value.Results.Where(result => !result.Succeeded).ToList();
            if (failedResults.Count > 0)
            {
                _logger.LogError(
                    "Azure AI Search rejected {FailedCount} proposition documents for framework {FrameworkId}: {FailureDetails}",
                    failedResults.Count,
                    frameworkId,
                    string.Join("; ", failedResults.Select(result => result.ErrorMessage)));
                throw new InvalidOperationException(
                    $"Azure AI Search rejected {failedResults.Count} proposition document(s) for framework {frameworkId}.");
            }
        }
    }

    public async Task<IReadOnlyList<Guid>?> FindCandidatePropositionsAsync(
        Guid frameworkId,
        float[] queryEmbedding,
        int candidateLimit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(queryEmbedding);
        if (!IsEnabled)
            return null;
        if (queryEmbedding.Length != VectorDimensions)
            throw new ArgumentException($"Search embeddings must contain exactly {VectorDimensions} dimensions.", nameof(queryEmbedding));
        if (candidateLimit is < 1 or > 500)
            throw new ArgumentOutOfRangeException(nameof(candidateLimit), "Candidate limit must be between 1 and 500.");

        await EnsureIndexAsync(cancellationToken);
        var invertedEmbedding = queryEmbedding.Select(value => -value).ToArray();
        var options = new SearchOptions
        {
            Filter = $"frameworkId eq '{frameworkId:N}'",
            Size = candidateLimit * 2,
            VectorSearch = new VectorSearchOptions()
        };
        options.Select.Add("propositionId");
        options.VectorSearch.Queries.Add(new VectorizedQuery(queryEmbedding)
        {
            KNearestNeighborsCount = candidateLimit,
            Fields = { "embedding" }
        });
        options.VectorSearch.Queries.Add(new VectorizedQuery(invertedEmbedding)
        {
            KNearestNeighborsCount = candidateLimit,
            Fields = { "embedding" }
        });

        var response = await _searchClient!.SearchAsync<SearchDocument>(options, cancellationToken);
        var propositionIds = new List<Guid>();
        await foreach (var result in response.Value.GetResultsAsync().WithCancellation(cancellationToken))
        {
            if (result.Document.TryGetValue("propositionId", out var idValue)
                && Guid.TryParse(idValue?.ToString(), out var propositionId))
            {
                propositionIds.Add(propositionId);
            }
        }

        return propositionIds.Distinct().ToList();
    }

    private async Task EnsureIndexAsync(CancellationToken cancellationToken)
    {
        if (_indexReady)
            return;

        await _indexLock.WaitAsync(cancellationToken);
        try
        {
            if (_indexReady)
                return;

            var vectorSearch = new VectorSearch();
            vectorSearch.Algorithms.Add(new HnswAlgorithmConfiguration(AlgorithmName));
            vectorSearch.Profiles.Add(new VectorSearchProfile(VectorProfileName, AlgorithmName));

            var index = new SearchIndex(IndexName)
            {
                Fields =
                {
                    new SimpleField("id", SearchFieldDataType.String) { IsKey = true, IsFilterable = true },
                    new SimpleField("frameworkId", SearchFieldDataType.String) { IsFilterable = true },
                    new SimpleField("propositionId", SearchFieldDataType.String),
                    new SearchableField("text"),
                    new SearchField("embedding", SearchFieldDataType.Collection(SearchFieldDataType.Single))
                    {
                        VectorSearchDimensions = VectorDimensions,
                        VectorSearchProfileName = VectorProfileName
                    }
                },
                VectorSearch = vectorSearch
            };

            await _indexClient!.CreateOrUpdateIndexAsync(index, cancellationToken: cancellationToken);
            _indexReady = true;
        }
        finally
        {
            _indexLock.Release();
        }
    }
}
