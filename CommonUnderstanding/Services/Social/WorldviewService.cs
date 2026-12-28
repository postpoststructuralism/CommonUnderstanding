using CommonUnderstanding.Data;
using CommonUnderstanding.Models.Social;
using CommonUnderstanding.Services.Social.Plugins;
using Microsoft.EntityFrameworkCore;

namespace CommonUnderstanding.Services.Social;

/// <summary>
/// Business logic for Worldview CRUD, chain management, Schwartz vector computation,
/// embedding centroid updates, and convergence scoring.
/// </summary>
public class WorldviewService
{
    private readonly IDbContextFactory<ApplicationDbContext> _dbFactory;
    private readonly WorldviewConvergencePlugin _convergencePlugin;
    private readonly XPAwardService _xpAwards;
    private readonly ISchwartzClassifierClient _schwartzClassifierClient;
    private readonly ILogger<WorldviewService> _logger;

    public WorldviewService(
        IDbContextFactory<ApplicationDbContext> dbFactory,
        WorldviewConvergencePlugin convergencePlugin,
        XPAwardService xpAwards,
        ISchwartzClassifierClient schwartzClassifierClient,
        ILogger<WorldviewService> logger)
    {
        _dbFactory = dbFactory;
        _convergencePlugin = convergencePlugin;
        _xpAwards = xpAwards;
        _schwartzClassifierClient = schwartzClassifierClient;
        _logger = logger;
    }

    // ── Worldview CRUD ────────────────────────────────────────────────────────

    public async Task<Worldview> CreateWorldviewAsync(
        string userId,
        string title,
        string? description,
        string[] tags,
        bool isPublic,
        CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        var worldview = new Worldview
        {
            Title = title,
            Description = description,
            UserId = userId,
            IsPublic = isPublic,
            Tags = tags
        };

        db.Worldviews.Add(worldview);
        await db.SaveChangesAsync(ct);

        return worldview;
    }

    public async Task<Worldview?> GetWorldviewAsync(Guid worldviewId, string? requestingUserId, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        var wv = await db.Worldviews
            .AsNoTracking()
            .Include(w => w.WorldviewChains)
                .ThenInclude(wc => wc.ArgumentChain)
            .FirstOrDefaultAsync(w => w.Id == worldviewId, ct);

        if (wv is null) return null;
        if (!wv.IsPublic && wv.UserId != requestingUserId) return null;

        return wv;
    }

    // ── Chain management ──────────────────────────────────────────────────────

    public async Task<bool> AddChainAsync(
        Guid worldviewId,
        Guid chainId,
        string requestingUserId,
        CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        var worldview = await db.Worldviews
            .Include(w => w.WorldviewChains)
            .FirstOrDefaultAsync(w => w.Id == worldviewId && w.UserId == requestingUserId, ct);

        if (worldview is null) return false;

        // Validate chain exists and is accessible
        var chain = await db.ArgumentChains
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == chainId && (c.IsPublic || c.UserId == requestingUserId), ct);

        if (chain is null) return false;

        if (worldview.WorldviewChains.Any(wc => wc.ArgumentChainId == chainId)) return true;

        worldview.WorldviewChains.Add(new WorldviewChain
        {
            WorldviewId = worldviewId,
            ArgumentChainId = chainId,
            OrderIndex = worldview.WorldviewChains.Count
        });

        await UpdateWorldviewMetadataAsync(worldview, db, ct);

        // Award XP when a worldview reaches 2+ chains and is published
        if (worldview.IsPublic && worldview.WorldviewChains.Count >= 2)
            await _xpAwards.AwardAsync(requestingUserId, 30, "Published Worldview with ≥2 chains", worldviewId, ct);

        return true;
    }

    public async Task<bool> RemoveChainAsync(
        Guid worldviewId,
        Guid chainId,
        string requestingUserId,
        CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        var worldview = await db.Worldviews
            .Include(w => w.WorldviewChains)
            .FirstOrDefaultAsync(w => w.Id == worldviewId && w.UserId == requestingUserId, ct);
        if (worldview is null) return false;

        var link = worldview.WorldviewChains.FirstOrDefault(item => item.ArgumentChainId == chainId);
        if (link is null) return false;

        worldview.WorldviewChains.Remove(link);
        db.WorldviewChains.Remove(link);
        await UpdateWorldviewMetadataAsync(worldview, db, ct);

        return true;
    }

    public async Task<bool> ReorderChainsAsync(
        Guid worldviewId,
        Guid[] orderedChainIds,
        string requestingUserId,
        CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        var worldview = await db.Worldviews
            .Include(w => w.WorldviewChains)
            .FirstOrDefaultAsync(w => w.Id == worldviewId && w.UserId == requestingUserId, ct);

        if (worldview is null) return false;

        for (int i = 0; i < orderedChainIds.Length; i++)
        {
            var wc = worldview.WorldviewChains.FirstOrDefault(c => c.ArgumentChainId == orderedChainIds[i]);
            if (wc is not null) wc.OrderIndex = i;
        }

        worldview.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return true;
    }

    // ── Convergence ───────────────────────────────────────────────────────────

    public async Task<ConvergenceResult> ComputeConvergenceAsync(
        Guid worldviewAId,
        Guid worldviewBId,
        bool includeNarrative = false,
        CancellationToken ct = default)
    {
        return await _convergencePlugin.ComputeConvergenceAsync(
            worldviewAId, worldviewBId, includeNarrative, ct);
    }

    // ── Metadata recomputation ────────────────────────────────────────────────

    /// <summary>
    /// Recomputes the Schwartz vector and embedding centroid for a worldview.
    /// Called when a chain is added or removed so derived metadata stays in the same save as the change.
    /// </summary>
    private async Task UpdateWorldviewMetadataAsync(
        Worldview worldview,
        ApplicationDbContext db,
        CancellationToken ct)
    {
        var chainIds = worldview.WorldviewChains
            .Select(link => link.ArgumentChainId)
            .Distinct()
            .ToList();
        List<ArgumentChain> chains = chainIds.Count == 0
            ? []
            : await db.ArgumentChains
                .AsNoTracking()
                .Where(chain => chainIds.Contains(chain.Id))
                .ToListAsync(ct);
        var allArgIds = chains
            .SelectMany(chain => chain.ArgumentIds)
            .Distinct()
            .ToList();
        List<SocialArgument> args = allArgIds.Count == 0
            ? []
            : await db.SocialArguments
                .AsNoTracking()
                .Where(argument => allArgIds.Contains(argument.Id))
                .ToListAsync(ct);

        // Aggregate Schwartz values (union)
        worldview.SchwartzValues = args
            .SelectMany(a => a.SchwartzValues)
            .Distinct()
            .ToArray();

        // Compute 10-dimensional Schwartz vector (frequency-weighted)
        worldview.SchwartzVector = await _schwartzClassifierClient.ComputeAsync(
            args.Select(argument => argument.SchwartzValues),
            ct);

        // Compute embedding centroid
        var embeddings = args.Select(a => a.Embedding).ToList();
        var centroid = ScoringAlgorithms.ComputeCentroid(embeddings);
        worldview.Embedding = centroid;

        worldview.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}
