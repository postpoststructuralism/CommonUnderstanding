using System.Net.Http.Json;

namespace CommonUnderstanding.Services.Social;

public interface ISchwartzClassifierClient
{
    bool IsRemoteConfigured { get; }

    Task<double[]> ComputeAsync(
        IEnumerable<IEnumerable<string>?> argumentValues,
        CancellationToken cancellationToken = default);
}

public sealed class SchwartzClassifierClient : ISchwartzClassifierClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<SchwartzClassifierClient> _logger;
    private readonly Uri? _endpoint;

    public SchwartzClassifierClient(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<SchwartzClassifierClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        var endpoint = configuration["SchwartzClassifier:Endpoint"];
        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            if (!Uri.TryCreate(endpoint.TrimEnd('/') + "/", UriKind.Absolute, out var parsedEndpoint)
                || (parsedEndpoint.Scheme != Uri.UriSchemeHttp && parsedEndpoint.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidOperationException("SchwartzClassifier:Endpoint must be an absolute HTTP or HTTPS URL.");
            }

            _endpoint = parsedEndpoint;
        }
    }

    public bool IsRemoteConfigured => _endpoint is not null;

    public async Task<double[]> ComputeAsync(
        IEnumerable<IEnumerable<string>?> argumentValues,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(argumentValues);
        var values = argumentValues
            .Select(items => (items ?? Array.Empty<string>()).ToArray())
            .ToArray();

        if (_endpoint is null || values.Length == 0)
            return SchwartzVectorCalculator.Compute(values);

        _logger.LogDebug("Requesting Schwartz classification for {ArgumentCount} argument records.", values.Length);
        using var response = await _httpClient.PostAsJsonAsync(
            new Uri(_endpoint, "classify"),
            new SchwartzClassifierRequest(values),
            cancellationToken);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<SchwartzClassifierResponse>(
            cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Schwartz classifier returned an empty response.");

        if (result.Vector.Length != SchwartzVectorCalculator.Dimensions.Length
            || result.Vector.Any(value => !double.IsFinite(value) || value < 0 || value > 1))
        {
            throw new InvalidDataException("Schwartz classifier returned an invalid vector.");
        }

        return result.Vector;
    }
}
