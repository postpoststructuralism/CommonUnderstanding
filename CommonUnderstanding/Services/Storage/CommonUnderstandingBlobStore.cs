using Azure.Core;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace CommonUnderstanding.Services.Storage;

public interface ICommonUnderstandingBlobStore
{
    bool IsEnabled { get; }

    Task StoreReferenceSourceAsync(
        Guid frameworkId,
        string version,
        string fileName,
        string contentType,
        Stream content,
        CancellationToken cancellationToken = default);

    Task ArchiveProjectExportAsync(
        Guid projectId,
        ReadOnlyMemory<byte> json,
        CancellationToken cancellationToken = default);
}

public sealed class CommonUnderstandingBlobStore : ICommonUnderstandingBlobStore
{
    private readonly BlobContainerClient? _referenceDocuments;
    private readonly BlobContainerClient? _projectExports;
    private readonly ILogger<CommonUnderstandingBlobStore> _logger;

    public CommonUnderstandingBlobStore(
        IConfiguration configuration,
        TokenCredential credential,
        ILogger<CommonUnderstandingBlobStore> logger)
    {
        _logger = logger;
        var serviceUri = configuration["BlobStorage:ServiceUri"];
        if (string.IsNullOrWhiteSpace(serviceUri))
            return;

        if (!Uri.TryCreate(serviceUri, UriKind.Absolute, out var endpoint)
            || endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("BlobStorage:ServiceUri must be an absolute HTTPS URL.");
        }

        var service = new BlobServiceClient(endpoint, credential);
        _referenceDocuments = service.GetBlobContainerClient("reference-documents");
        _projectExports = service.GetBlobContainerClient("project-exports");
    }

    public bool IsEnabled => _referenceDocuments is not null && _projectExports is not null;

    public async Task StoreReferenceSourceAsync(
        Guid frameworkId,
        string version,
        string fileName,
        string contentType,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        var container = _referenceDocuments
            ?? throw new InvalidOperationException("Blob Storage is not configured for this application.");
        var blobName = BuildReferenceBlobName(frameworkId, version, fileName);
        var blob = container.GetBlobClient(blobName);
        await blob.UploadAsync(content, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders
            {
                ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType
            }
        }, cancellationToken);

        _logger.LogInformation("Stored source document for reference framework {FrameworkId}.", frameworkId);
    }

    public async Task ArchiveProjectExportAsync(
        Guid projectId,
        ReadOnlyMemory<byte> json,
        CancellationToken cancellationToken = default)
    {
        var container = _projectExports
            ?? throw new InvalidOperationException("Blob Storage is not configured for this application.");
        var blobName = $"projects/{projectId:D}/exports/{DateTime.UtcNow:yyyyMMdd'T'HHmmssfff'Z'}-{Guid.NewGuid():N}.json";
        var blob = container.GetBlobClient(blobName);
        using var content = new MemoryStream(json.ToArray(), writable: false);
        await blob.UploadAsync(content, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" }
        }, cancellationToken);

        _logger.LogInformation("Archived project export for {ProjectId}.", projectId);
    }

    private static string BuildReferenceBlobName(Guid frameworkId, string version, string fileName)
    {
        var safeVersion = Uri.EscapeDataString(version.Trim());
        var safeFileName = Uri.EscapeDataString(Path.GetFileName(fileName));
        return $"frameworks/{frameworkId:D}/versions/{safeVersion}/{safeFileName}";
    }
}
