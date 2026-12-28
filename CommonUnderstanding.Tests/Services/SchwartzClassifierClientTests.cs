using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CommonUnderstanding.Services.Social;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonUnderstanding.Tests.Services;

public sealed class SchwartzClassifierClientTests
{
    [Fact]
    public async Task ComputeAsync_PostsArgumentValuesAndReturnsValidatedVector()
    {
        var expectedVector = Enumerable.Range(0, SchwartzVectorCalculator.Dimensions.Length)
            .Select(index => index / 10d)
            .ToArray();
        string? postedValues = null;
        using var httpClient = new HttpClient(new StubHandler(async (request, cancellationToken) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://classifier.test/classify", request.RequestUri?.ToString());
            postedValues = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new SchwartzClassifierResponse(expectedVector))
            };
        }));
        var client = CreateClient(httpClient, "https://classifier.test/");

        var vector = await client.ComputeAsync([new[] { "Power", "Benevolence" }]);

        Assert.Equal(expectedVector, vector);
        using var payload = JsonDocument.Parse(postedValues!);
        Assert.Equal("Power", payload.RootElement.GetProperty("argumentValues")[0][0].GetString());
    }

    [Fact]
    public async Task ComputeAsync_RejectsInvalidClassifierVector()
    {
        using var httpClient = new HttpClient(new StubHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new SchwartzClassifierResponse(new double[9]))
            })));
        var client = CreateClient(httpClient, "https://classifier.test/");

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            client.ComputeAsync([new[] { "Power" }]));
    }

    private static SchwartzClassifierClient CreateClient(HttpClient httpClient, string endpoint)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SchwartzClassifier:Endpoint"] = endpoint
            })
            .Build();
        return new SchwartzClassifierClient(
            httpClient,
            configuration,
            NullLogger<SchwartzClassifierClient>.Instance);
    }

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => sendAsync(request, cancellationToken);
    }
}
