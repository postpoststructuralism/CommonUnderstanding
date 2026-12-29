using System.Text.Json;
using CommonUnderstanding.Data;
using CommonUnderstanding.Models;
using Microsoft.EntityFrameworkCore;

namespace CommonUnderstanding.Services.News;

public sealed record BriefingPreferences(string Interests, string Expertise);

public sealed class BriefingPreferenceStore(IDbContextFactory<ApplicationDbContext> factory)
{
    private const string Scope = "world-events:briefing-preferences:v1";
    private const int MaxLength = 300;
    private static readonly BriefingPreferences Empty = new("", "");

    private static IQueryable<JournalEntry> Owned(ApplicationDbContext db, string owner) =>
        db.JournalEntries.Where(e => e.UserId == owner && e.SessionId == Scope &&
            !e.IsShared && e.Kind == JournalEntryKind.Reflection);

    public async Task<BriefingPreferences> ReadAsync(string owner, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        await using var db = await factory.CreateDbContextAsync(ct);
        var content = await Owned(db, owner).AsNoTracking()
            .OrderByDescending(e => e.Id)
            .Select(e => e.Content)
            .FirstOrDefaultAsync(ct);

        return content is null ? Empty : JsonSerializer.Deserialize<BriefingPreferences>(content) ?? Empty;
    }

    public async Task SaveAsync(string owner, string interests, string expertise, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentNullException.ThrowIfNull(interests);
        ArgumentNullException.ThrowIfNull(expertise);

        interests = interests.Trim();
        expertise = expertise.Trim();
        if (interests.Length > MaxLength)
            throw new ArgumentOutOfRangeException(nameof(interests), $"Interests must be {MaxLength} characters or fewer.");
        if (expertise.Length > MaxLength)
            throw new ArgumentOutOfRangeException(nameof(expertise), $"Expertise must be {MaxLength} characters or fewer.");

        await using var db = await factory.CreateDbContextAsync(ct);
        var entries = await Owned(db, owner).ToListAsync(ct);
        if (string.IsNullOrEmpty(interests) && string.IsNullOrEmpty(expertise))
        {
            db.JournalEntries.RemoveRange(entries);
        }
        else if (entries.Count == 0)
        {
            db.JournalEntries.Add(new JournalEntry
            {
                UserId = owner,
                SessionId = Scope,
                IsShared = false,
                Kind = JournalEntryKind.Reflection,
                Title = "Private World Events briefing preferences",
                Content = JsonSerializer.Serialize(new BriefingPreferences(interests, expertise))
            });
        }
        else
        {
            var entry = entries[0];
            entry.Content = JsonSerializer.Serialize(new BriefingPreferences(interests, expertise));
            db.JournalEntries.RemoveRange(entries.Skip(1));
        }

        await db.SaveChangesAsync(ct);
    }
}
