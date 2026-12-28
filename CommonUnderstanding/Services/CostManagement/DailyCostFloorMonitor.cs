using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Core;
using Microsoft.Extensions.Options;

namespace CommonUnderstanding.Services.CostManagement;

public sealed class DailyCostFloorMonitor
{
    private const string CostManagementScope = "https://management.azure.com/.default";
    private const string ApiVersion = "2023-11-01";
    private static readonly string[] Workloads =
    [
        "app-service",
        "azure-sql-database",
        "ai-search",
        "schwartz-classifier",
        "container-registry",
        "azure-front-door",
        "api-management",
        "app-configuration"
    ];

    private readonly TokenCredential _credential;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly DailyCostFloorCheckOptions _options;
    private readonly ILogger<DailyCostFloorMonitor> _logger;

    public DailyCostFloorMonitor(
        TokenCredential credential,
        IHttpClientFactory httpClientFactory,
        IOptions<DailyCostFloorCheckOptions> options,
        ILogger<DailyCostFloorMonitor> logger)
    {
        _credential = credential;
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task CheckDayAsync(DateOnly costDateUtc, CancellationToken cancellationToken = default)
    {
        var groups = new[] { _options.ResourceGroupName, _options.AdditionalResourceGroupName }
            .OfType<string>()
            .Where(group => !string.IsNullOrWhiteSpace(group))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var amounts = Workloads.ToDictionary(workload => workload, _ => 0m, StringComparer.OrdinalIgnoreCase);
        var currency = _options.BillingCurrency;
        foreach (var group in groups)
        {
            using var document = await QueryCostsAsync(group, costDateUtc, cancellationToken);
            if (document is null)
                continue;

            var costs = ParseDailyCosts(document.RootElement, costDateUtc, groups.Length > 1);
            if (costs.Currency is not null && !string.Equals(costs.Currency, currency, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Cost Management reported {costs.Currency}, but the configured billing currency is {currency}.");

            foreach (var (workload, amount) in costs.Amounts)
                amounts[workload] += amount;
        }

        foreach (var workload in Workloads)
        {
            var reportedCost = amounts[workload];
            var actualUsd = reportedCost / _options.UsdToBillingCurrency;
            if (actualUsd < _options.FloorUsd)
            {
                _logger.LogWarning(
                    "Daily workload cost floor below target: {Workload} on {CostDateUtc} spent {ActualUsd:F4} USD ({ReportedCost:F4} {BillingCurrency}); required at least {FloorUsd:F2} USD. FloorCheckStatus={FloorCheckStatus}.",
                    workload,
                    costDateUtc,
                    actualUsd,
                    reportedCost,
                    currency,
                    _options.FloorUsd,
                    "BelowFloor");
            }
            else
            {
                _logger.LogInformation(
                    "Daily workload cost floor met: {Workload} on {CostDateUtc} spent {ActualUsd:F4} USD ({ReportedCost:F4} {BillingCurrency}); target {FloorUsd:F2} USD. FloorCheckStatus={FloorCheckStatus}.",
                    workload,
                    costDateUtc,
                    actualUsd,
                    reportedCost,
                    currency,
                    _options.FloorUsd,
                    "Met");
            }
        }
    }

    private async Task<JsonDocument?> QueryCostsAsync(string resourceGroupName, DateOnly costDateUtc, CancellationToken cancellationToken)
    {
        var token = await _credential.GetTokenAsync(
            new TokenRequestContext([CostManagementScope]),
            cancellationToken);
        var scope = $"subscriptions/{Uri.EscapeDataString(_options.SubscriptionId)}/resourceGroups/{Uri.EscapeDataString(resourceGroupName)}";
        var requestUri = $"https://management.azure.com/{scope}/providers/Microsoft.CostManagement/query?api-version={ApiVersion}";
        var nextDay = costDateUtc.AddDays(1);
        var requestBody = new
        {
            type = "Usage",
            timeframe = "Custom",
            timePeriod = new
            {
                from = $"{costDateUtc:yyyy-MM-dd}T00:00:00Z",
                to = $"{nextDay:yyyy-MM-dd}T00:00:00Z"
            },
            dataset = new
            {
                granularity = "Daily",
                aggregation = new
                {
                    totalCost = new { name = "PreTaxCost", function = "Sum" }
                },
                grouping = new object[]
                {
                    new { type = "TagKey", name = "workload" },
                    new { type = "Dimension", name = "ResourceId" }
                }
            }
        };

        const int maxAttempts = 3;
        var client = _httpClientFactory.CreateClient(nameof(DailyCostFloorMonitor));
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, requestUri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
            request.Content = JsonContent.Create(requestBody);
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
                return null;
            if (response.IsSuccessStatusCode)
            {
                await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
                return await JsonDocument.ParseAsync(responseStream, cancellationToken: cancellationToken);
            }

            var errorContent = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.StatusCode is not (System.Net.HttpStatusCode.TooManyRequests or System.Net.HttpStatusCode.ServiceUnavailable)
                || attempt == maxAttempts)
            {
                throw new HttpRequestException(
                    $"Cost Management query failed with HTTP {(int)response.StatusCode} ({response.StatusCode}): {errorContent}",
                    null,
                    response.StatusCode);
            }

            await Task.Delay(GetRetryDelay(response, attempt), cancellationToken);
        }

        throw new InvalidOperationException("Cost Management query ended without a response.");
    }

    private static TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt)
    {
        var retryAfter = response.Headers.RetryAfter;
        var delay = retryAfter?.Delta
            ?? (retryAfter?.Date is { } retryDate ? retryDate - DateTimeOffset.UtcNow : null);

        if (delay is null
            && response.Headers.TryGetValues("x-ms-ratelimit-microsoft.consumption-retry-after", out var values)
            && int.TryParse(values.FirstOrDefault(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var retrySeconds))
        {
            delay = TimeSpan.FromSeconds(retrySeconds);
        }

        var seconds = Math.Clamp(delay?.TotalSeconds ?? attempt * 5d, 1d, 120d);
        return TimeSpan.FromSeconds(seconds);
    }

    internal static DailyCostResult ParseDailyCosts(JsonElement root, DateOnly costDateUtc, bool consolidated = false)
    {
        if (!root.TryGetProperty("properties", out var properties)
            || !properties.TryGetProperty("columns", out var columnsElement)
            || !properties.TryGetProperty("rows", out var rowsElement))
        {
            throw new InvalidDataException("Cost Management returned a response without columns or rows.");
        }

        var columns = columnsElement.EnumerateArray()
            .Select(column => column.TryGetProperty("name", out var name) ? name.GetString() : null)
            .ToArray();
        var costIndex = FindColumn(columns, "PreTaxCost");
        var dateIndex = FindColumn(columns, "UsageDate");
        var currencyIndex = FindColumn(columns, "Currency");
        var resourceIdIndex = FindColumn(columns, "ResourceId");
        var workloadIndex = FindColumn(columns, "TagValue", "workload");
        var rows = rowsElement.EnumerateArray().ToArray();

        if (costIndex < 0 || dateIndex < 0 || currencyIndex < 0 || (consolidated && resourceIdIndex < 0))
            throw new InvalidDataException("Cost Management response omitted PreTaxCost, UsageDate, or Currency.");

        if (workloadIndex < 0 && rows.Length > 0)
        {
            var tagKeyIndex = FindColumn(columns, "TagKey");
            if (tagKeyIndex >= 0 && rows.Any(row =>
                    tagKeyIndex < row.GetArrayLength()
                    && Workloads.Contains(ReadString(row[tagKeyIndex]), StringComparer.OrdinalIgnoreCase)))
            {
                workloadIndex = tagKeyIndex;
            }
        }

        if (workloadIndex < 0 && rows.Length > 0)
        {
            for (var index = 0; index < columns.Length; index++)
            {
                if (index == costIndex || index == dateIndex || index == currencyIndex || index == resourceIdIndex)
                    continue;

                if (rows.Any(row => index < row.GetArrayLength() && Workloads.Contains(ReadString(row[index]), StringComparer.OrdinalIgnoreCase)))
                {
                    workloadIndex = index;
                    break;
                }
            }
        }

        if (workloadIndex < 0 && rows.Length > 0 && (!consolidated || resourceIdIndex < 0))
            throw new InvalidDataException("Cost Management response omitted the workload tag grouping.");

        var amounts = Workloads.ToDictionary(workload => workload, _ => 0m, StringComparer.OrdinalIgnoreCase);
        string? currency = null;
        foreach (var row in rows)
        {
            if ((consolidated && resourceIdIndex >= row.GetArrayLength())
                || workloadIndex >= row.GetArrayLength()
                || costIndex >= row.GetArrayLength()
                || dateIndex >= row.GetArrayLength()
                || currencyIndex >= row.GetArrayLength())
            {
                throw new InvalidDataException("Cost Management returned a row with fewer values than its columns.");
            }

            if (!DateTime.TryParseExact(
                    ReadString(row[dateIndex]),
                    "yyyyMMdd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var rowDate)
                || DateOnly.FromDateTime(rowDate) != costDateUtc)
            {
                continue;
            }

            var workload = workloadIndex >= 0 ? ReadString(row[workloadIndex]) : string.Empty;
            if (consolidated && resourceIdIndex >= 0 && resourceIdIndex < row.GetArrayLength())
            {
                var resourceId = ReadString(row[resourceIdIndex]);
                if (resourceId.EndsWith("/Microsoft.Web/serverfarms/asp-common-understanding-dev-bb19", StringComparison.OrdinalIgnoreCase)
                    || resourceId.EndsWith("/Microsoft.Sql/servers/sql-cu-central-7f31/databases/CommonUnderstanding", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (resourceId.EndsWith("/resourceGroups/CommonUnderstanding/providers/Microsoft.Web/serverfarms/common-understanding-v2-plan", StringComparison.OrdinalIgnoreCase))
                    workload = "app-service";
                if (resourceId.EndsWith("/resourceGroups/CommonUnderstanding/providers/Microsoft.Sql/servers/cu-sql-zhpcjg/databases/CommonUnderstanding", StringComparison.OrdinalIgnoreCase))
                    workload = "azure-sql-database";
            }
            if (!amounts.ContainsKey(workload) && resourceIdIndex >= 0
                && resourceIdIndex < row.GetArrayLength())
            {
                var resourceId = ReadString(row[resourceIdIndex]);
                if (resourceId.Contains("/providers/Microsoft.Compute/disks/", StringComparison.OrdinalIgnoreCase)
                    && resourceId.EndsWith("-osdisk", StringComparison.OrdinalIgnoreCase))
                {
                    workload = "schwartz-classifier";
                }
            }

            if (!amounts.ContainsKey(workload))
                continue;

            if (!decimal.TryParse(ReadString(row[costIndex]), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
                throw new InvalidDataException("Cost Management returned an invalid PreTaxCost value.");

            var rowCurrency = ReadString(row[currencyIndex]);
            if (currency is not null && !string.Equals(currency, rowCurrency, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Cost Management returned multiple billing currencies for one cost date.");

            currency = rowCurrency;
            amounts[workload] += amount;
        }

        return new DailyCostResult(amounts, currency);
    }

    private static int FindColumn(IReadOnlyList<string?> columns, params string[] names)
    {
        for (var index = 0; index < columns.Count; index++)
        {
            if (columns[index] is { } column && names.Contains(column, StringComparer.OrdinalIgnoreCase))
                return index;
        }

        return -1;
    }

    private static string ReadString(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.Null => string.Empty,
        _ => value.ToString()
    };
}

internal sealed record DailyCostResult(
    IReadOnlyDictionary<string, decimal> Amounts,
    string? Currency);
