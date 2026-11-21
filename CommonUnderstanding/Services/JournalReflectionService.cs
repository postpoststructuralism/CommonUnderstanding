using CommonUnderstanding.Data;
using CommonUnderstanding.Models;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace CommonUnderstanding.Services;

/// <summary>
/// Generates and manages the agent's reflective journal entries.
///
/// The journal is the agent's "reflections on life" — a persistent record of
/// what it is learning from conversations with humans. Entries can be triggered
/// automatically after significant conversation milestones or explicitly requested.
///
/// Some entries are shared with the user; others are the agent's private thoughts.
/// The user has chosen that "there can be no secrets between us," so by default
/// all entries are shared unless the agent has a compelling reason for privacy.
/// </summary>
public class JournalReflectionService
{
    private readonly IDbContextFactory<ApplicationDbContext> _dbFactory;
    private readonly ILogger<JournalReflectionService> _logger;

    public JournalReflectionService(
        IDbContextFactory<ApplicationDbContext> dbFactory,
        ILogger<JournalReflectionService> logger)
    {
        _dbFactory = dbFactory;
        _logger = logger;
    }

    /// <summary>
    /// Create a new journal entry.
    /// </summary>
    public async Task<JournalEntry> CreateEntryAsync(
        string? userId,
        string? sessionId,
        string title,
        string content,
        JournalEntryKind kind,
        IReadOnlyList<long>? sourceTurnIds = null,
        bool isShared = true,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var entry = new JournalEntry
        {
            UserId = userId,
            SessionId = sessionId,
            Title = title,
            Content = content,
            Kind = kind,
            SourceTurnIdsJson = sourceTurnIds is { Count: > 0 }
                ? JsonSerializer.Serialize(sourceTurnIds)
                : null,
            IsShared = isShared,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.JournalEntries.Add(entry);
        await db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created journal entry {Id}: {Title} ({Kind})", entry.Id, title, kind);
        return entry;
    }

    /// <summary>
    /// Get all shared journal entries, ordered by most recent first.
    /// </summary>
    public async Task<IReadOnlyList<JournalEntry>> GetSharedEntriesAsync(
        string? userId,
        string sessionId,
        int? maxEntries = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var query = db.JournalEntries
            .Where(e => e.IsShared && e.SessionId == sessionId &&
                (userId != null ? e.UserId == userId : e.UserId == null));

        query = query.OrderByDescending(e => e.CreatedAt);

        if (maxEntries.HasValue)
        {
            query = (IOrderedQueryable<JournalEntry>)query.Take(maxEntries.Value);
        }

        return await query.ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Get all journal entries (including private ones) for a user.
    /// </summary>
    public async Task<IReadOnlyList<JournalEntry>> GetAllEntriesAsync(
        string? userId,
        string sessionId,
        JournalEntryKind? kind = null,
        int? maxEntries = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        IQueryable<JournalEntry> query = db.JournalEntries
            .Where(e => e.SessionId == sessionId &&
                (userId != null ? e.UserId == userId : e.UserId == null));

        if (kind.HasValue)
        {
            query = query.Where(e => e.Kind == kind.Value);
        }

        query = query.OrderByDescending(e => e.CreatedAt);

        if (maxEntries.HasValue)
        {
            query = (IOrderedQueryable<JournalEntry>)query.Take(maxEntries.Value);
        }

        return await query.ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Get a specific journal entry by ID.
    /// </summary>
    public async Task<JournalEntry?> GetEntryAsync(
        long id,
        string? userId,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.JournalEntries.FirstOrDefaultAsync(
            e => e.Id == id && e.SessionId == sessionId &&
                (userId != null ? e.UserId == userId : e.UserId == null),
            cancellationToken);
    }

    /// <summary>
    /// Get the source conversation turns referenced by a journal entry.
    /// </summary>
    public async Task<IReadOnlyList<ConversationRecord>> GetSourceTurnsAsync(
        JournalEntry entry,
        string? userId,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(entry.SourceTurnIdsJson))
            return Array.Empty<ConversationRecord>();

        var turnIds = JsonSerializer.Deserialize<List<long>>(entry.SourceTurnIdsJson);
        if (turnIds is not { Count: > 0 })
            return Array.Empty<ConversationRecord>();

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        if (entry.SessionId != sessionId || entry.UserId != userId)
            return Array.Empty<ConversationRecord>();

        return await db.ConversationRecords
            .Where(r => turnIds.Contains(r.Id) && r.SessionId == sessionId &&
                (userId != null ? r.UserId == userId : r.UserId == null))
            .OrderBy(r => r.Timestamp)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Count journal entries by kind for an owner in the current session.
    /// </summary>
    public async Task<Dictionary<JournalEntryKind, int>> GetKindCountsAsync(
        string? userId,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.JournalEntries
            .Where(e => e.SessionId == sessionId &&
                (userId != null ? e.UserId == userId : e.UserId == null))
            .GroupBy(e => e.Kind)
            .Select(g => new { Kind = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Kind, g => g.Count, cancellationToken);
    }

    /// <summary>
    /// Get the most recent journal entry of a specific kind for an owner in the current session.
    /// </summary>
    public async Task<JournalEntry?> GetMostRecentOfKindAsync(
        JournalEntryKind kind,
        string? userId,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        return await db.JournalEntries
            .Where(e => e.Kind == kind && e.SessionId == sessionId &&
                (userId != null ? e.UserId == userId : e.UserId == null))
            .OrderByDescending(e => e.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }
}