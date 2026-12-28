using CommonUnderstanding.Services.Social;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonUnderstanding.Tests.Services;

public class RelatedPublicArgumentsServiceTests
{
    [Fact]
    public async Task FindAsync_UsesCurrentPublicDataInSearchOrderAndLimitsResults()
    {
        var sourceId = Guid.NewGuid();
        var staleId = Guid.NewGuid();
        var ranked = Enumerable.Range(1, 6)
            .Select(i => new RelatedPublicArgument(Guid.NewGuid(), $"Current claim {i}"))
            .ToArray();
        var service = CreateService(new StubSearch(_ =>
            [sourceId, staleId, ranked[0].Id, .. ranked.Select(a => a.Id)]),
            new StubFeed([.. ranked.Reverse()]));

        var result = Assert.IsType<RelatedPublicArgumentsResult>(await service.FindAsync("Map proposition", sourceId, default));

        Assert.False(result.Unavailable);
        Assert.Equal(ranked.Take(5), result.Arguments);
    }

    [Fact]
    public async Task FindAsync_DistinguishesUnavailableFromAnEmptyResult()
    {
        var missingCandidate = CreateService(new StubSearch(_ => [Guid.NewGuid()]), new StubFeed([]));
        var unavailable = CreateService(new StubSearch(_ => [Guid.NewGuid()]), new StubFeed(() => throw new HttpRequestException("Unavailable")));

        var empty = Assert.IsType<RelatedPublicArgumentsResult>(await missingCandidate.FindAsync("Map proposition", null, default));
        Assert.False(empty.Unavailable);
        Assert.Empty(empty.Arguments);
        var failed = Assert.IsType<RelatedPublicArgumentsResult>(await unavailable.FindAsync("Map proposition", null, default));
        Assert.True(failed.Unavailable);
        Assert.Empty(failed.Arguments);
    }

    [Fact]
    public async Task FindAsync_DoesNotQueryWhenDisabled()
    {
        var service = CreateService(new StubSearch(_ => throw new InvalidOperationException(), enabled: false), new StubFeed([]));

        Assert.Null(await service.FindAsync("Map proposition", null, default));
    }

    private static RelatedPublicArgumentsService CreateService(IPublicArgumentSearch search, IPublicArgumentFeed feed) =>
        new(search, feed, NullLogger<RelatedPublicArgumentsService>.Instance);

    private sealed class StubSearch(Func<string, IReadOnlyList<Guid>> candidates, bool enabled = true) : IPublicArgumentSearch
    {
        public bool IsEnabled => enabled;

        public Task<IReadOnlyList<Guid>> FindCandidatesAsync(string text, CancellationToken ct) =>
            Task.FromResult(candidates(text));
    }

    private sealed class StubFeed(Func<IReadOnlyList<RelatedPublicArgument>> arguments) : IPublicArgumentFeed
    {
        public StubFeed(IReadOnlyList<RelatedPublicArgument> arguments) : this(() => arguments) { }

        public Task<IReadOnlyList<RelatedPublicArgument>> GetCurrentAsync(CancellationToken ct) => Task.FromResult(arguments());
    }
}
