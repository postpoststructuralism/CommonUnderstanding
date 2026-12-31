using System.Net;
using System.Text.Json;
using CommonUnderstanding.Models.CommunityAction;
using CommonUnderstanding.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonUnderstanding.Tests.Services;

public sealed class TransitionJobBoardServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task BrowseUsesOnlyFixedFeedRequestsAndKeepsWorkingWhenASourceFails()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var clients = new FeedClient(uri => uri.Host switch
        {
            "www.arbeitnow.com" => Ok(JsonSerializer.Serialize(new { data = new[] { Arbeitnow("Warehouse Lead", true, 1) } })),
            "www.arbeitnow.co.uk" => new(HttpStatusCode.ServiceUnavailable),
            "remoteok.com" => Ok("[{\"legal\":\"Attribution\"}]"),
            "jobicy.com" => Ok("""
                {"jobs":[{"jobTitle":"Warehouse Lead","companyName":"Example","jobGeo":"Canada","pubDate":"2026-12-29T12:00:00Z","url":"https://jobicy.com/jobs/1"},
                {"jobTitle":"Warehouse Assistant","companyName":"Example","jobGeo":"Canada","pubDate":"2026-12-29T12:00:00Z","expiryDate":"2026-12-30T11:59:00Z","url":"https://jobicy.com/jobs/2"},
                {"jobTitle":"Warehouse Assistant","companyName":"Example","jobGeo":"Canada","pubDate":"2026-12-29T12:00:00Z","url":"https://another.example/jobs/3"}]}
                """),
            "himalayas.app" => Ok("""
                {"jobs":[{"title":"Warehouse Planner","companyName":"Example","locationRestrictions":["Canada"],"pubDate":1798545600,"expiryDate":1798804800,
                "guid":"https://himalayas.app/companies/example/jobs/planner", "applicationLink":"https://example.com/apply?utm_source=api"}]}
                """),
            _ => Ok("""
                <rss><channel><item><title>Example: Warehouse Coordinator</title><region>Canada</region>
                <pubDate>Tue, 29 Dec 2026 12:00:00 +0000</pubDate><expires_at>Fri, 01 Jan 2027 12:00:00 +0000</expires_at>
                <link>https://weworkremotely.com/remote-jobs/warehouse-coordinator</link></item></channel></rss>
                """)
        });
        var board = new TransitionJobBoardService(clients, cache, new FixedClock(), NullLogger<TransitionJobBoardService>.Instance);

        var result = await board.BrowseAsync(new() { Keyword = "warehouse example", Location = "CANADA", RemoteOnly = true }, default);

        Assert.Equal(3, result.MatchCount);
        Assert.Single(result.Jobs, job => job.Title == "Warehouse Lead");
        Assert.Contains(result.Jobs, job => job is { Title: "Warehouse Coordinator", Source: "We Work Remotely" });
        Assert.Equal("https://example.com/apply?utm_source=api",
            Assert.Single(result.Jobs, job => job.Source == "Himalayas").ApplyLink?.OriginalString);
        Assert.Equal("Arbeitnow (UK)", Assert.Single(result.Sources, source => !source.Available).Source);

        var empty = await board.BrowseAsync(new() { Keyword = "not a match" }, default);
        Assert.Empty(empty.Jobs);
        Assert.Equal(6, clients.Requests.Count);
        Assert.All(clients.Requests, uri => Assert.DoesNotContain("warehouse", uri.AbsoluteUri, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task PagesAreBoundedAndDoNotMixInNonRemoteOrOutdatedListings()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var clients = new FeedClient(uri => uri.Host == "www.arbeitnow.com"
            ? Ok(JsonSerializer.Serialize(new { data = Enumerable.Range(1, 25).Select(i => Arbeitnow($"Job {i}", true, i))
                .Append(Arbeitnow("On-site job", false, 1)).Append(Arbeitnow("Old job", true, 31)) }))
            : new(HttpStatusCode.ServiceUnavailable));
        var board = new TransitionJobBoardService(clients, cache, new FixedClock(), NullLogger<TransitionJobBoardService>.Instance);

        var first = await board.BrowseAsync(new() { RemoteOnly = true }, default);
        var last = await board.BrowseAsync(new() { RemoteOnly = true, PageNumber = int.MaxValue }, default);

        Assert.Equal(25, first.MatchCount);
        Assert.Equal(20, first.Jobs.Count);
        Assert.Equal("Job 1", first.Jobs[0].Title);
        Assert.Equal(2, last.Filters.PageNumber);
        Assert.Equal(5, last.Jobs.Count);
        Assert.Equal("Job 21", last.Jobs[0].Title);
    }

    private static object Arbeitnow(string title, bool remote, int age) => new
    {
        title, company_name = "Example", location = "Canada", remote,
        url = $"https://www.arbeitnow.com/jobs/{Uri.EscapeDataString(title)}",
        created_at = Now.AddDays(-age).ToUnixTimeSeconds()
    };

    [Fact]
    public async Task AdviceSearchesBeyondTheFirstPageAndKeepsProfileOutOfFeedRequests()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var clients = new FeedClient(uri => uri.Host == "www.arbeitnow.com"
            ? Ok(JsonSerializer.Serialize(new { data = Enumerable.Range(1, 24).Select(i => Arbeitnow($"General role {i}", true, i))
                .Append(Arbeitnow("Warehouse Planner", true, 25)).Append(Arbeitnow("Warehouse Manager", false, 1)) }))
            : new(HttpStatusCode.ServiceUnavailable));
        var board = new TransitionJobBoardService(clients, cache, new FixedClock(), NullLogger<TransitionJobBoardService>.Instance);

        var result = await board.FindAdviceCandidatesAsync(new() { Strengths = "Warehouse inventory", RemoteOnly = true }, default);

        Assert.Equal("Warehouse Planner", result.Jobs[0].Title);
        Assert.All(result.Jobs, job => Assert.True(job.Remote));
        Assert.All(clients.Requests, uri => Assert.DoesNotContain("warehouse", uri.AbsoluteUri, StringComparison.OrdinalIgnoreCase));
    }

    private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FeedClient(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler, IHttpClientFactory
    {
        public System.Collections.Concurrent.ConcurrentBag<Uri> Requests { get; } = [];
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(respond(request.RequestUri!));
        }
    }
}
