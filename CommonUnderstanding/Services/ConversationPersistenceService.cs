using CommonUnderstanding.Data;
using CommonUnderstanding.Models;
using Microsoft.EntityFrameworkCore;

namespace CommonUnderstanding.Services;

/// <summary>
/// Persists and retrieves conversation turns from the database.
///
/// This replaces the in-memory <see cref="ConversationTurn"/> list with durable,
/// queryable storage. Each turn is saved immediately after the agent responds,
/// so conversations survive restarts and can be revisited.
/// </summary>
public class ConversationPersistenceService
{
    private readonly IDbContextFactory<ApplicationDbContext> _dbFactory;
    private readonly ILogger<ConversationPersistenceService> _logger;

    public ConversationPersistenceService(
        IDbContextFactory<ApplicationDbContext> dbFactory,
        ILogger<ConversationPersistenceService> logger)
    {
        _dbFactory = dbFactory;
        _logger = logger;
    }

    /// <summary>
    /// Save a single conversation turn to the database.
    /// </summary>
    public async Task<ConversationRecord> SaveTurnAsync(
        string? userId,
        string sessionId,
        string userMessage,
        string agentResponse,
        string? agentInternalReflection = null,
        ConversationTokenUsage? tokenUsage = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var record = new ConversationRecord
        {
            UserId = userId,
            SessionId = sessionId,
            UserMessage = userMessage,
            AgentResponse = agentResponse,
            AgentInternalReflection = agentInternalReflection,
            InputTokens = tokenUsage?.InputTokens,
            OutputTokens = tokenUsage?.OutputTokens,
            TotalTokens = tokenUsage?.TotalTokens,
            Timestamp = DateTimeOffset.UtcNow
        };

        db.ConversationRecords.Add(record);
        await db.SaveChangesAsync(cancellationToken);

        _logger.LogDebug("Saved conversation turn {Id} for session {SessionId}", record.Id, sessionId);
        return record;
    }

    /// <summary>
    /// Get the full conversation history for a session, ordered chronologically.
    /// </summary>
    public async Task<IReadOnlyList<ConversationRecord>> GetSessionHistoryAsync(
        string? userId,
        string sessionId,
        int? maxTurns = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var query = db.ConversationRecords
            .Where(r => r.SessionId == sessionId &&
                (userId != null ? r.UserId == userId : r.UserId == null))
            .OrderBy(r => r.Timestamp);

        if (maxTurns.HasValue)
        {
            query = (IOrderedQueryable<ConversationRecord>)query.Take(maxTurns.Value);
        }

        return await query.ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Get the most recent turns for a session, suitable for the agent's context window.
    /// </summary>
    public async Task<IReadOnlyList<ConversationRecord>> GetRecentHistoryAsync(
        string? userId,
        string sessionId,
        int count = 20,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.ConversationRecords
            .Where(r => r.SessionId == sessionId &&
                (userId != null ? r.UserId == userId : r.UserId == null))
            .OrderByDescending(r => r.Timestamp)
            .Take(count)
            .OrderBy(r => r.Timestamp)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Get all conversation history for a user across all sessions.
    /// </summary>
    public async Task<IReadOnlyList<ConversationRecord>> GetUserHistoryAsync(
        string userId,
        int? maxTurns = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var query = db.ConversationRecords
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.Timestamp);

        if (maxTurns.HasValue)
        {
            query = (IOrderedQueryable<ConversationRecord>)query.Take(maxTurns.Value);
        }

        var results = await query.ToListAsync(cancellationToken);
        results.Reverse(); // Return chronological order
        return results;
    }

    /// <summary>
    /// Get the total number of turns in a session.
    /// </summary>
    public async Task<int> GetSessionTurnCountAsync(
        string? userId,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.ConversationRecords
            .Where(r => r.SessionId == sessionId &&
                (userId != null ? r.UserId == userId : r.UserId == null))
            .CountAsync(cancellationToken);
    }

    /// <summary>
    /// Get token usage for the latest request, current session, and all-time scope.
    /// </summary>
    public async Task<ConversationTokenUsageSummary> GetTokenUsageSummaryAsync(
        string? userId,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var scopedRecords = db.ConversationRecords.Where(r =>
            userId != null ? r.UserId == userId : r.UserId == null && r.SessionId == sessionId);
        var latest = await scopedRecords
            .Where(r => r.SessionId == sessionId)
            .OrderByDescending(r => r.Timestamp)
            .ThenByDescending(r => r.Id)
            .Select(r => new { r.InputTokens, r.OutputTokens, r.TotalTokens })
            .FirstOrDefaultAsync(cancellationToken);

        var sessionRecords = scopedRecords.Where(r => r.SessionId == sessionId);
        var sessionTokens = await sessionRecords.SumAsync(r => r.TotalTokens, cancellationToken);
        var lifetimeTokens = await scopedRecords.SumAsync(r => r.TotalTokens, cancellationToken);
        var hasSessionUsage = await sessionRecords.AnyAsync(r => r.TotalTokens != null, cancellationToken);
        var hasLifetimeUsage = await scopedRecords.AnyAsync(r => r.TotalTokens != null, cancellationToken);

        return new ConversationTokenUsageSummary(
            new ConversationTokenUsage(latest?.InputTokens, latest?.OutputTokens, latest?.TotalTokens),
            hasSessionUsage ? sessionTokens : null,
            hasLifetimeUsage ? lifetimeTokens : null);
    }

    /// <summary>
    /// Get all distinct session IDs for a user, ordered by most recent activity.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetUserSessionsAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.ConversationRecords
            .Where(r => r.UserId == userId)
            .GroupBy(r => r.SessionId)
            .OrderByDescending(g => g.Max(r => r.Timestamp))
            .Select(g => g.Key)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Get turns that occurred within a time window, for reflection generation.
    /// </summary>
    public async Task<IReadOnlyList<ConversationRecord>> GetTurnsInWindowAsync(
        string? userId,
        string sessionId,
        DateTimeOffset since,
        DateTimeOffset until,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.ConversationRecords
            .Where(r => r.SessionId == sessionId
                        && (userId != null ? r.UserId == userId : r.UserId == null)
                        && r.Timestamp >= since
                        && r.Timestamp <= until)
            .OrderBy(r => r.Timestamp)
            .ToListAsync(cancellationToken);
    }
}