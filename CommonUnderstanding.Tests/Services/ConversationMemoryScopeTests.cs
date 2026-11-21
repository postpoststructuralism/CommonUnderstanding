using CommonUnderstanding.Data;
using CommonUnderstanding.Models;
using CommonUnderstanding.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonUnderstanding.Tests.Services;

public sealed class ConversationMemoryScopeTests
{
    [Fact]
    public async Task SessionHistoryIncludesOnlyMatchingOwnerAndSession()
    {
        var factory = CreateFactory();
        await using (var db = factory.CreateDbContext())
        {
            db.ConversationRecords.AddRange(
                Record("owner-a", "session-a", "included"),
                Record("owner-b", "session-a", "other owner"),
                Record("owner-a", "session-b", "other session"),
                Record(null, "session-a", "anonymous"));
            await db.SaveChangesAsync();
        }

        var service = new ConversationPersistenceService(factory, NullLogger<ConversationPersistenceService>.Instance);

        var history = await service.GetSessionHistoryAsync("owner-a", "session-a");

        Assert.Equal("included", Assert.Single(history).UserMessage);
    }

    [Fact]
    public async Task UserHistoryReturnsMostRecentTurnsAcrossSessionsInChronologicalOrder()
    {
        var factory = CreateFactory();
        var now = DateTimeOffset.UtcNow;
        await using (var db = factory.CreateDbContext())
        {
            db.ConversationRecords.AddRange(
                Record("owner-a", "session-a", "oldest", now.AddMinutes(-4)),
                Record("owner-a", "session-b", "middle", now.AddMinutes(-2)),
                Record("owner-a", "session-a", "newest", now),
                Record("owner-b", "session-a", "other owner", now.AddMinutes(1)));
            await db.SaveChangesAsync();
        }

        var service = new ConversationPersistenceService(factory, NullLogger<ConversationPersistenceService>.Instance);

        var history = await service.GetUserHistoryAsync("owner-a", maxTurns: 2);

        Assert.Equal(new[] { "middle", "newest" }, history.Select(record => record.UserMessage));
    }

    [Fact]
    public async Task SharedReflectionReadIsSessionScopedAndHonorsLimit()
    {
        var factory = CreateFactory();
        var now = DateTimeOffset.UtcNow;
        await using (var db = factory.CreateDbContext())
        {
            db.JournalEntries.AddRange(
                Entry("owner-a", "session-a", "oldest", now.AddMinutes(-3)),
                Entry("owner-a", "session-a", "middle", now.AddMinutes(-2)),
                Entry("owner-a", "session-a", "newest", now.AddMinutes(-1)),
                Entry("owner-b", "session-a", "other owner", now),
                Entry("owner-a", "session-b", "other session", now),
                Entry("owner-a", "session-a", "private", now, isShared: false));
            await db.SaveChangesAsync();
        }

        var service = new JournalReflectionService(factory, NullLogger<JournalReflectionService>.Instance);

        var reflections = await service.GetSharedEntriesAsync("owner-a", "session-a", maxEntries: 2);

        Assert.Equal(new[] { "newest", "middle" }, reflections.Select(entry => entry.Title));
    }

    private static ConversationRecord Record(
        string? userId,
        string sessionId,
        string message,
        DateTimeOffset? timestamp = null) => new()
    {
        UserId = userId,
        SessionId = sessionId,
        UserMessage = message,
        AgentResponse = "response",
        Timestamp = timestamp ?? DateTimeOffset.UtcNow
    };

    private static JournalEntry Entry(string? userId, string? sessionId, string title, DateTimeOffset createdAt, bool isShared = true) => new()
    {
        UserId = userId,
        SessionId = sessionId,
        Title = title,
        Content = "reflection",
        CreatedAt = createdAt,
        IsShared = isShared
    };

    private static FixtureDbFactory CreateFactory()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new FixtureDbFactory(options);
    }

    private sealed class FixtureDbFactory(DbContextOptions<ApplicationDbContext> options)
        : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext() => new(options, new DatabaseProviderInfo(false));
    }
}
