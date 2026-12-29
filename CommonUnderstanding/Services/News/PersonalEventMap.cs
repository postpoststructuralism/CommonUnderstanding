using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CommonUnderstanding.Data;
using CommonUnderstanding.Models;
using Microsoft.EntityFrameworkCore;

namespace CommonUnderstanding.Services.News;

public sealed record EventPosition(string StoryId, string StoryTitle, string Proposition, string Position,
    string? Condition, string? Bridge, int? GraphNodeId, string? MappingReason, string SourceUrl, string Revision,
    string? Reflection = null);
public sealed record SavedEventPosition(long Id, DateTimeOffset SavedAt, EventPosition Value);

public sealed class PersonalEventMap(IDbContextFactory<ApplicationDbContext> factory)
{
    private const string Scope = "world-events:private:v1";

    public static string Revision(WorldEventCard story) => Convert.ToHexStringLower(
        SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(story))));

    private static IQueryable<JournalEntry> Owned(ApplicationDbContext db, string owner) =>
        db.JournalEntries.Where(e => e.UserId == owner && e.SessionId == Scope && !e.IsShared && e.Kind == JournalEntryKind.Reflection);

    public async Task SaveAsync(string owner, WorldEventCard story, int number, string stance,
        string? condition, string? bridge, CancellationToken ct, string? reflection = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        if (story.Mode != "reviewed" || story.Propositions is not { } claims || number < 1 || number > claims.Count ||
            stance is not ("agree" or "qualified" or "disagree" or "unknown" or "not-applicable") ||
            condition?.Length > 1500 || bridge?.Length > 1500 || reflection?.Length > 1500)
            throw new ArgumentException("Invalid reflection.");
        var claim = claims[number - 1];
        var value = new EventPosition(story.StoryId, story.Title, claim.Text, stance, condition?.Trim(), bridge?.Trim(),
            claim.GraphNodeId, claim.MappingReason, story.Sources[claim.SourceIndex - 1].Url.AbsoluteUri,
            Revision(story), reflection?.Trim());
        await using var db = await factory.CreateDbContextAsync(ct);
        db.JournalEntries.Add(new JournalEntry { UserId = owner, SessionId = Scope, IsShared = false,
            Kind = JournalEntryKind.Reflection, Title = "Private World Events reflection", Content = JsonSerializer.Serialize(value) });
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SavedEventPosition>> ReadAsync(string owner, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await Owned(db, owner).AsNoTracking().OrderByDescending(e => e.Id)
            .Select(e => new { e.Id, e.CreatedAt, e.Content }).ToListAsync(ct);
        return rows.Select(r => new SavedEventPosition(r.Id, r.CreatedAt,
            JsonSerializer.Deserialize<EventPosition>(r.Content)!)).ToList();
    }

    public async Task<bool> DeleteAsync(string owner, long id, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        await using var db = await factory.CreateDbContextAsync(ct);
        var entry = await Owned(db, owner).SingleOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null) return false;
        db.JournalEntries.Remove(entry);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
