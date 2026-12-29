using CommonUnderstanding.Data;
using CommonUnderstanding.Services.News;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CommonUnderstanding.Tests.Services;

public sealed class PersonalEventMapTests
{
    private sealed class Factory : IDbContextFactory<ApplicationDbContext>
    {
        private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        public ApplicationDbContext CreateDbContext() => new(options, new DatabaseProviderInfo(false));
    }

    private readonly WorldEventCard story = new("Example", [new("Outlet", "Headline", new Uri("https://example.org/1"),
        "Attribution", new Uri("https://example.org/terms"))], "Question", "Summary", null,
        [new("Original proposition", "Claim", 1, null, 690, "Related topic")], "report-1");

    [Fact]
    public async Task PersonalPositionsAreIsolatedVersionedAndDeletable()
    {
        var factory = new Factory();
        var map = new PersonalEventMap(factory);
        await map.SaveAsync("a", story, 1, "qualified", " Only weekends ", "Check hours", default);
        var entry = Assert.Single(await map.ReadAsync("a", default));
        Assert.Equal("Only weekends", entry.Value.Condition);
        Assert.Equal(690, entry.Value.GraphNodeId);
        Assert.NotEqual(PersonalEventMap.Revision(story with { ReviewedSummary = "Correction" }), entry.Value.Revision);
        Assert.Empty(await map.ReadAsync("b", default));
        Assert.False(await map.DeleteAsync("b", entry.Id, default));
        await using var db = factory.CreateDbContext();
        Assert.False((await db.JournalEntries.SingleAsync()).IsShared);
        Assert.True(await map.DeleteAsync("a", entry.Id, default));
        Assert.Empty(await map.ReadAsync("a", default));
    }

    [Fact]
    public async Task RejectsInventedPositionsAndUnreviewedStories()
    {
        var map = new PersonalEventMap(new Factory());
        await Assert.ThrowsAsync<ArgumentException>(() => map.SaveAsync("a", story, 2, "agree", null, null, default));
        await Assert.ThrowsAsync<ArgumentException>(() => map.SaveAsync("a", story, 1, "invented", null, null, default));
        await Assert.ThrowsAsync<ArgumentException>(() => map.SaveAsync("a", story with { Mode = "source" }, 1, "agree", null, null, default));
        Assert.Empty(await map.ReadAsync("a", default));
    }

    [Fact]
    public async Task SavesGuidedReflectionOnlyWithTheExplicitPrivatePosition()
    {
        var map = new PersonalEventMap(new Factory());
        await map.SaveAsync("reader", story, 1, "unknown", null, null, default,
            "I would want to compare the original schedule with the revised one.");
        var saved = Assert.Single(await map.ReadAsync("reader", default));
        Assert.Equal("I would want to compare the original schedule with the revised one.", saved.Value.Reflection);
        await Assert.ThrowsAsync<ArgumentException>(() => map.SaveAsync("reader", story, 1, "unknown", null, null, default,
            new string('x', 1501)));
        Assert.Single(await map.ReadAsync("reader", default));
    }
}
