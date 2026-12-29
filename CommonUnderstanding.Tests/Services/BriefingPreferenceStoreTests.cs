using CommonUnderstanding.Data;
using CommonUnderstanding.Models;
using CommonUnderstanding.Services.News;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CommonUnderstanding.Tests.Services;

public sealed class BriefingPreferenceStoreTests
{
    private sealed class Factory : IDbContextFactory<ApplicationDbContext>
    {
        private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

        public ApplicationDbContext CreateDbContext() => new(options, new DatabaseProviderInfo(false));
    }

    [Fact]
    public async Task PreferencesArePrivateOwnerScopedAndDeletedWhenBothBlank()
    {
        var factory = new Factory();
        var store = new BriefingPreferenceStore(factory);

        Assert.Equal(new BriefingPreferences("", ""), await store.ReadAsync("owner-a", default));
        await store.SaveAsync("owner-a", "  climate policy ", "  ", default);

        Assert.Equal(new BriefingPreferences("climate policy", ""), await store.ReadAsync("owner-a", default));
        Assert.Equal(new BriefingPreferences("", ""), await store.ReadAsync("owner-b", default));

        await using (var db = factory.CreateDbContext())
        {
            var entry = await db.JournalEntries.SingleAsync();
            Assert.Equal("owner-a", entry.UserId);
            Assert.StartsWith("world-events:briefing-preferences:", entry.SessionId);
            Assert.False(entry.IsShared);
            Assert.Equal(JournalEntryKind.Reflection, entry.Kind);
        }

        await store.SaveAsync("owner-a", " ", "\t", default);
        Assert.Equal(new BriefingPreferences("", ""), await store.ReadAsync("owner-a", default));
        await using var emptyDb = factory.CreateDbContext();
        Assert.Empty(await emptyDb.JournalEntries.ToListAsync());
    }

    [Fact]
    public async Task PreferencesTrimValuesAndEnforceThreeHundredCharacterLimit()
    {
        var store = new BriefingPreferenceStore(new Factory());
        var max = new string('x', 300);

        await store.SaveAsync("owner", max, " expertise ", default);
        Assert.Equal(new BriefingPreferences(max, "expertise"), await store.ReadAsync("owner", default));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            store.SaveAsync("owner", new string('x', 301), "", default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            store.SaveAsync("owner", "", new string('x', 301), default));
    }
}
