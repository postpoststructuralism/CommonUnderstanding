using System.Net;
using System.Text.Json;
using CommonUnderstanding.Models;
using CommonUnderstanding.Services.Provenance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace CommonUnderstanding.Tests.Services;

public sealed class WikipediaFirstPassTests
{
    [Fact]
    public async Task LiveWikipediaReturnsRevisionAndReferencesWhenRequested()
    {
        if (Environment.GetEnvironmentVariable("CU_WIKIPEDIA_LIVE_TESTS") != "1")
            return;

        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new Uri("https://en.wikipedia.org/")
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "CommonUnderstanding/0.1 (https://github.com/postpoststructuralism/CommonUnderstanding)");
        var ai = new FakeChat(Plan("Global sea level has risen.", "sea level rise"),
            """[{"index":0,"comparison":"consistent"}]""");
        var (result, _) = await CreateService(client).CheckAsync(MakeKernel(ai), "Global sea level has risen.", default);
        var lead = Assert.Single(result.Claims);
        Assert.Equal("citation-leads", lead.Status);
        Assert.Equal("Sea level rise", lead.Article!.Title);
        Assert.True(lead.Article.RevisionId > 0);
        Assert.NotEmpty(lead.Article.References);
    }

    [Fact]
    public async Task ComparesCitedPassageAndKeepsVersionedReferencesSeparateFromVerification()
    {
        const string input = "Sea level has risen. My draft contact details should remain private.";
        var ai = new FakeChat(Plan("Sea level has risen.", "sea level rise"),
            """[{"index":0,"comparison":"consistent"},{"index":99,"comparison":"verified"}]""");
        var handler = new StubHandler(uri => uri.Query.Contains("generator=search", StringComparison.Ordinal)
            ? Reply("""{"query":{"pages":[{"title":"Sea level rise","lastrevid":42}]}}""")
            : Reply(JsonSerializer.Serialize(new { parse = new { text = """
                <p>Global sea level rises.<sup><a href="#cite_note-match">1</a></sup><sup><a href="#cite_note-missing">2</a></sup></p>
                <p>Unrelated events.<sup><a href="#cite_note-other">3</a></sup></p>
                <ol><li id="cite&#95;note-match">A report</li><li id="cite_note-other">Another report</li></ol>
                """ } })));
        using var client = MakeClient(handler);
        var (result, usage) = await CreateService(client).CheckAsync(MakeKernel(ai), input, default);

        var lead = Assert.Single(result.Claims);
        Assert.Equal("citation-leads", lead.Status);
        Assert.Equal("consistent", lead.Comparison);
        Assert.Equal("https://en.wikipedia.org/w/index.php?oldid=42#cite_note-match",
            lead.Article!.ReferenceUrl(Assert.Single(lead.Article.References)));
        Assert.Contains("not been independently checked", result.Summary);
        Assert.Equal(30, usage.TotalTokens);
        Assert.All(handler.Requests, uri => Assert.Equal("en.wikipedia.org", uri.Host));
        Assert.Contains("gsrsearch=sea%20level%20rise", handler.Requests[0].AbsoluteUri);
        Assert.DoesNotContain("private", handler.Requests[0].AbsoluteUri);
        Assert.Contains("oldid=42", handler.Requests[1].Query);
        Assert.Contains("Global sea level rises", ai.Inputs[1]);
        Assert.DoesNotContain("Unrelated events", ai.Inputs[1]);
        var stored = WikipediaFirstPassResult.FromStorage(result.ToStorage());
        Assert.Equal(lead.Comparison, Assert.Single(stored!.Claims).Comparison);
    }

    [Theory]
    [InlineData("""{"claims":[]}""", "no-public-claims")]
    [InlineData("not json", "unavailable")]
    [InlineData("""{"claims":[{"statement":"Private fact","query":"person@example.com"}]}""", "unavailable")]
    [InlineData("""{"claims":[{"statement":"Private fact","query":"account 123456"}]}""", "unavailable")]
    public async Task DoesNotSendNoClaimMalformedOrSensitiveQueries(string plan, string status)
    {
        var ai = new FakeChat(plan);
        var handler = new StubHandler(_ => throw new InvalidOperationException("Unexpected HTTP call."));
        using var client = MakeClient(handler);
        var (result, _) = await CreateService(client).CheckAsync(MakeKernel(ai), "example", default);
        Assert.Equal(status, result.Status);
        Assert.All(result.Claims, claim => Assert.Equal("unavailable", claim.Status));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{}", "no-match")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}", "unavailable")]
    [InlineData(HttpStatusCode.OK, """{"error":{"code":"ratelimited"}}""", "unavailable")]
    public async Task DistinguishesNoMatchFromOutage(HttpStatusCode code, string response, string status)
    {
        var handler = new StubHandler(_ => Reply(response, code));
        using var client = MakeClient(handler);
        var ai = new FakeChat(Plan("Sea level has risen.", "sea level rise"));
        var (result, _) = await CreateService(client).CheckAsync(MakeKernel(ai), "example", default);
        var lead = Assert.Single(result.Claims);
        Assert.Equal(status, lead.Status);
        Assert.Null(lead.Comparison);
        Assert.Null(lead.Article);
    }

    [Fact]
    public async Task UnrelatedReferencesAndUncitedPassagesAreNotCompared()
    {
        var handler = new StubHandler(uri => uri.Query.Contains("generator=search", StringComparison.Ordinal)
            ? Reply("""{"query":{"pages":[{"title":"Sea level rise","lastrevid":42}]}}""")
            : Reply("""{"parse":{"text":"<p>Sea level rise is a topic.</p><li id='cite_note-other'>Unrelated</li>"}}"""));
        using var client = MakeClient(handler);
        var ai = new FakeChat(Plan("Sea level has risen.", "sea level rise"));
        var (result, _) = await CreateService(client).CheckAsync(MakeKernel(ai), "example", default);
        var lead = Assert.Single(result.Claims);
        Assert.Equal("background-only", lead.Status);
        Assert.Empty(lead.Article!.References);
        Assert.Null(lead.Comparison);
        Assert.Single(ai.Inputs);
    }

    [Fact]
    public async Task CallerCancellationIsNotReportedAsUnavailable()
    {
        using var cancellation = new CancellationTokenSource();
        var handler = new StubHandler(_ => { cancellation.Cancel(); cancellation.Token.ThrowIfCancellationRequested(); return Reply("{}"); });
        using var client = MakeClient(handler);
        var ai = new FakeChat(Plan("Sea level has risen.", "sea level rise"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateService(client).CheckAsync(MakeKernel(ai), "example", cancellation.Token));
    }

    private static string Plan(string statement, string query) =>
        JsonSerializer.Serialize(new { claims = new[] { new { statement, query } } });

    private static WikipediaFirstPassService CreateService(HttpClient client) =>
        new(client, NullLogger<WikipediaFirstPassService>.Instance);

    private static HttpClient MakeClient(HttpMessageHandler handler) => new(handler)
    {
        BaseAddress = new Uri("https://en.wikipedia.org/")
    };

    private static HttpResponseMessage Reply(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body) };

    private static Kernel MakeKernel(FakeChat chat)
    {
        var builder = Kernel.CreateBuilder();
        builder.Services.AddSingleton<IChatCompletionService>(chat);
        return builder.Build();
    }

    private sealed class StubHandler(Func<Uri, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(reply(request.RequestUri!));
        }
    }

    private sealed class FakeChat(params string[] responses) : IChatCompletionService
    {
        public List<string> Inputs { get; } = [];
        public IReadOnlyDictionary<string, object?> Attributes { get; } = new Dictionary<string, object?>();

        public Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(ChatHistory history,
            PromptExecutionSettings? settings = null, Kernel? kernel = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var response = responses[Inputs.Count];
            Inputs.Add(history[^1].Content!);
            return Task.FromResult<IReadOnlyList<ChatMessageContent>>([new(AuthorRole.Assistant, response,
                metadata: new Dictionary<string, object?> { ["PromptTokenCount"] = 10, ["CandidatesTokenCount"] = 5 })]);
        }

        public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(ChatHistory history,
            PromptExecutionSettings? settings = null, Kernel? kernel = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
