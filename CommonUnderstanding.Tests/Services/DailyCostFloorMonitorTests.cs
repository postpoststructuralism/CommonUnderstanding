using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Azure.Core;
using CommonUnderstanding.Services.CostManagement;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CommonUnderstanding.Tests.Services;

public sealed class DailyCostFloorMonitorTests
{
    [Fact]
    public void ConsolidatedCosts_UseLiveResourcesWithoutCountingDuplicateHostingOrUnusedSql()
    {
        using var document = JsonDocument.Parse("""
        {"properties":{"columns":[{"name":"PreTaxCost"},{"name":"UsageDate"},{"name":"Currency"},{"name":"ResourceId"},{"name":"TagValue"}],"rows":[
          [1.2,20261216,"CAD","/resourceGroups/CommonUnderstanding/providers/Microsoft.Web/serverfarms/common-understanding-v2-plan",null],
          [4.2,20261216,"CAD","/resourceGroups/CommonUnderstanding/providers/Microsoft.Sql/servers/cu-sql-zhpcjg/databases/CommonUnderstanding",null],
          [9,20261216,"CAD","/rg/providers/Microsoft.Web/serverfarms/asp-common-understanding-dev-bb19","app-service"],
          [9,20261216,"CAD","/rg/providers/Microsoft.Sql/servers/sql-cu-central-7f31/databases/CommonUnderstanding","azure-sql-database"]
        ]}}
        """);

        var result = DailyCostFloorMonitor.ParseDailyCosts(document.RootElement, new DateOnly(2026, 12, 16), consolidated: true);

        Assert.Equal(1.2m, result.Amounts["app-service"]);
        Assert.Equal(4.2m, result.Amounts["azure-sql-database"]);
    }

    [Fact]
    public void ParseDailyCosts_SumsTaggedCostsForRequestedDayOnly()
    {
        using var document = JsonDocument.Parse("""
        {
          "properties": {
            "columns": [
              { "name": "PreTaxCost" },
              { "name": "UsageDate" },
              { "name": "Currency" },
              { "name": "ResourceId" },
              { "name": "TagValue" }
            ],
            "rows": [
              [1.25, 20261216, "CAD", "/subscriptions/s/resourceGroups/r/providers/Microsoft.Web/sites/app", "app-service"],
              [0.35, 20261216, "CAD", "/subscriptions/s/resourceGroups/r/providers/Microsoft.Web/sites/app", "app-service"],
              [9.00, 20261215, "CAD", "/subscriptions/s/resourceGroups/r/providers/Microsoft.Web/sites/app", "app-service"],
              [2.00, 20261216, "CAD", "/subscriptions/s/resourceGroups/r/providers/Microsoft.Search/searchServices/search", "ai-search"],
              [50.00, 20261216, "CAD", "/subscriptions/s/resourceGroups/r/providers/Microsoft.Web/sites/other", "untracked"]
            ]
          }
        }
        """);

        var result = DailyCostFloorMonitor.ParseDailyCosts(
            document.RootElement,
            new DateOnly(2026, 12, 16));

        Assert.Equal("CAD", result.Currency);
        Assert.Equal(1.60m, result.Amounts["app-service"]);
        Assert.Equal(2.00m, result.Amounts["ai-search"]);
        Assert.Equal(0m, result.Amounts["azure-sql-database"]);
    }

    [Fact]
    public void ParseDailyCosts_RejectsRowsWhenWorkloadGroupingIsMissing()
    {
        using var document = JsonDocument.Parse("""
        {
          "properties": {
            "columns": [
              { "name": "PreTaxCost" },
              { "name": "UsageDate" },
              { "name": "Currency" },
              { "name": "ResourceId" }
            ],
            "rows": [[1.0, 20261216, "CAD", "/subscriptions/s/resourceGroups/r/providers/Microsoft.Web/sites/app"]]
          }
        }
        """);

        Assert.Throws<InvalidDataException>(() => DailyCostFloorMonitor.ParseDailyCosts(
            document.RootElement,
            new DateOnly(2026, 12, 16)));
    }

    [Fact]
    public async Task CheckDayAsync_RetriesTransientCostManagementThrottle()
    {
        var throttledResponse = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        throttledResponse.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
        var successResponse = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
            {
              "properties": {
                "columns": [
                  { "name": "PreTaxCost" },
                  { "name": "UsageDate" },
                  { "name": "Currency" },
                  { "name": "TagValue" }
                ],
                "rows": []
              }
            }
            """, System.Text.Encoding.UTF8, "application/json")
        };
        var handler = new SequenceHandler(throttledResponse, successResponse);
        var monitor = new DailyCostFloorMonitor(
            new TestTokenCredential(),
            new TestHttpClientFactory(handler),
            Options.Create(new DailyCostFloorCheckOptions
            {
                SubscriptionId = "00000000-0000-0000-0000-000000000001",
                ResourceGroupName = "cost-test",
                BillingCurrency = "CAD",
                UsdToBillingCurrency = 1.4m
            }),
            NullLogger<DailyCostFloorMonitor>.Instance);

        await monitor.CheckDayAsync(new DateOnly(2026, 12, 16));

        Assert.Equal(2, handler.CallCount);
    }

    private sealed class TestTokenCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new("test-token", DateTimeOffset.UtcNow.AddHours(1));

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AccessToken("test-token", DateTimeOffset.UtcNow.AddHours(1)));
    }

    private sealed class TestHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class SequenceHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private int _callCount;

        public int CallCount => _callCount;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responses[Interlocked.Increment(ref _callCount) - 1]);
    }
}
