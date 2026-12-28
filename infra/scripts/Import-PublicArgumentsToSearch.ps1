[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [switch]$AllowProductionRead
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$env:AZURE_EXTENSION_DIR = Join-Path $env:TEMP 'cu-az-empty-extensions'

$productionFeedUri = 'https://common-understanding-v2.azurewebsites.net/api/feed?sort=recent&limit=100'
$searchEndpoint = 'https://srch-cu-central-7f31.search.windows.net'
$indexName = 'public-social-arguments'
$searchApiVersion = '2024-07-01'
$vectorDimensions = 256
$embeddingVersion = 'local-char-ngram-v1'

if (-not $AllowProductionRead) {
    throw 'Production feed export requires the explicit -AllowProductionRead switch.'
}

Add-Type -TypeDefinition @'
using System;

public static class PublicArgumentEmbedding
{
    private const int Dimensions = 256;
    private const int MinNgram = 2;
    private const int MaxNgram = 4;

    public static float[] Generate(string text)
    {
        if (String.IsNullOrWhiteSpace(text)) return new float[Dimensions];

        var vector = new float[Dimensions];
        var lower = text.ToLowerInvariant();
        var ngramCount = 0;

        for (var n = MinNgram; n <= MaxNgram; n++)
        {
            for (var i = 0; i <= lower.Length - n; i++)
            {
                var hash = GetDeterministicHash(lower.Substring(i, n));
                var index = Math.Abs(hash) % Dimensions;
                vector[index] += (hash & 1) == 0 ? 1.0f : -1.0f;
                ngramCount++;
            }
        }

        if (ngramCount == 0) return vector;

        var magnitude = 0.0f;
        for (var i = 0; i < Dimensions; i++) magnitude += vector[i] * vector[i];
        magnitude = (float)Math.Sqrt(magnitude);
        if (magnitude > 0.0001f)
        {
            for (var i = 0; i < Dimensions; i++) vector[i] /= magnitude;
        }

        return vector;
    }

    private static int GetDeterministicHash(string value)
    {
        unchecked
        {
            var hash = (int)2166136261u;
            foreach (var character in value)
            {
                hash ^= character;
                hash *= 16777619;
            }
            return hash;
        }
    }
}
'@

$feed = Invoke-RestMethod -Method Get -Uri $productionFeedUri -TimeoutSec 60 -ErrorAction Stop
$arguments = @($feed.items)
if ($arguments.Count -eq 0) { throw 'The production public feed returned no arguments.' }
if ($arguments.Count -ge 100) {
    throw 'The public feed reached its 100-item limit; refusing an incomplete backfill.'
}

$ids = @($arguments | ForEach-Object { [string]$_.id } | Where-Object { $_ } | Sort-Object -Unique)
if ($ids.Count -ne $arguments.Count) {
    throw 'The production public feed returned duplicate or missing argument identifiers.'
}

$searchToken = az account get-access-token --resource https://search.azure.com --query accessToken --output tsv
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($searchToken)) {
    throw 'Could not acquire an Azure AI Search token.'
}
$searchHeaders = @{ Authorization = "Bearer $searchToken" }
$indexUri = "$searchEndpoint/indexes('$indexName')?api-version=$searchApiVersion"
$index = Invoke-RestMethod -Method Get -Uri $indexUri -Headers $searchHeaders -ErrorAction Stop
$embeddingField = $index.fields | Where-Object name -eq 'embedding' | Select-Object -First 1
if ($index.name -ne $indexName -or $null -eq $embeddingField -or $embeddingField.dimensions -ne $vectorDimensions) {
    throw "Search index '$indexName' does not match the app's $vectorDimensions-dimensional embedding schema."
}

$documents = [System.Collections.Generic.List[object]]::new()
foreach ($argument in $arguments) {
    $claimText = [string]$argument.claimText
    $warrantText = [string]$argument.warrantText
    $embeddingText = "$claimText $warrantText".Trim()
    $tagValues = @()
    if ($null -ne $argument.tags) {
        $tagValues = @($argument.tags | ForEach-Object { [string]$_ })
    }
    $document = [ordered]@{
        '@search.action' = 'upload'
        id = ([string]$argument.id).ToLowerInvariant()
        title = [string]$argument.title
        claimText = $claimText
        warrantText = $warrantText
        tags = $tagValues
        embeddingVersion = $embeddingVersion
        embedding = [PublicArgumentEmbedding]::Generate($embeddingText)
    }
    $documents.Add($document)
}

$indexDocumentsUri = "$searchEndpoint/indexes('$indexName')/docs/search.index?api-version=$searchApiVersion"
$indexedCount = 0
for ($start = 0; $start -lt $documents.Count; $start += 100) {
    $end = [Math]::Min($start + 99, $documents.Count - 1)
    $batch = @($documents[$start..$end])
    $body = ConvertTo-Json -InputObject @{ value = $batch } -Depth 8 -Compress
    $response = Invoke-RestMethod -Method Post -Uri $indexDocumentsUri -Headers $searchHeaders -ContentType 'application/json' -Body $body -ErrorAction Stop
    $failed = @($response.value | Where-Object { -not $_.status })
    if ($failed.Count -gt 0) {
        throw "Azure AI Search rejected $($failed.Count) public argument document(s); first status code: $($failed[0].statusCode)."
    }
    $indexedCount += @($response.value).Count
}

$countUri = "$searchEndpoint/indexes/$indexName/docs/`$count?api-version=$searchApiVersion"
$documentCount = [int](Invoke-RestMethod -Method Get -Uri $countUri -Headers $searchHeaders -ErrorAction Stop)
if ($indexedCount -ne $documents.Count -or $documentCount -ne $documents.Count) {
    throw "Search verification mismatch: uploaded $indexedCount of $($documents.Count); service reports $documentCount."
}

$verificationVector = [PublicArgumentEmbedding]::Generate(
    "$($arguments[0].claimText) $($arguments[0].warrantText)".Trim())
$vectorQuery = @{
    vectorQueries = @(@{
        kind = 'vector'
        vector = $verificationVector
        fields = 'embedding'
        k = 1
    })
    select = 'id'
    top = 1
}
$vectorResponse = Invoke-RestMethod -Method Post `
    -Uri "$searchEndpoint/indexes('$indexName')/docs/search?api-version=$searchApiVersion" `
    -Headers $searchHeaders `
    -ContentType 'application/json' `
    -Body (ConvertTo-Json -InputObject $vectorQuery -Depth 6 -Compress) `
    -ErrorAction Stop
$vectorResultCount = @($vectorResponse.value).Count
if ($vectorResultCount -lt 1) { throw 'Azure AI Search vector smoke test returned no public argument.' }

"Indexed $indexedCount public, published, non-shadow-banned arguments from the production feed. Vector dimension: $vectorDimensions ($embeddingVersion). Search document count: $documentCount; vector smoke-test results: $vectorResultCount. Author IDs were not copied; no SQL firewall rule was changed."
