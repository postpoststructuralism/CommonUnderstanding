using CommonUnderstanding.Data;
using CommonUnderstanding.Models.CommunityAction;
using Microsoft.EntityFrameworkCore;

namespace CommonUnderstanding.Services;

public sealed class EconomicNodeNetworkService(ApplicationDbContext db)
{
    public async Task<EconomicDirectory> BrowseAsync(string account, string? area, string? theme, CancellationToken ct)
    {
        var listings = db.CommunityActionNodeListings.AsNoTracking();
        var owned = await listings.Where(listing => db.CommunityActionPlanningNodes.Any(node =>
            node.Id == listing.NodeId && node.StewardId == account)).OrderBy(listing => listing.Name).ToListAsync(ct);
        var query = listings;
        if (!string.IsNullOrWhiteSpace(area))
        {
            var term = area.Trim().ToLowerInvariant();
            query = query.Where(listing => listing.AreaServed != null && listing.AreaServed.ToLower().Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(theme))
        {
            var term = theme.Trim().ToLowerInvariant();
            query = query.Where(listing => listing.Themes != null && listing.Themes.ToLower().Contains(term));
        }
        var matches = await query.OrderBy(listing => listing.Name).ThenBy(listing => listing.NodeId).Take(50).ToListAsync(ct);
        return new(area, theme, matches, owned,
            matches.Count > 0 || owned.Count > 0 || await listings.AnyAsync(ct));
    }

    public async Task<EconomicListingReview> ReviewAsync(PlanningNode node, CancellationToken ct)
    {
        var rows = await (from connection in db.CommunityActionNodeConnections.AsNoTracking()
                          where connection.FromId == node.Id || connection.ToId == node.Id
                          let incoming = connection.ToId == node.Id
                          let otherId = incoming ? connection.FromId : connection.ToId
                          join listing in db.CommunityActionNodeListings.AsNoTracking() on otherId equals listing.NodeId
                          orderby listing.Name, connection.Kind
                          select new EconomicConnectionRow(otherId, listing.Name, connection.Kind, incoming, connection.Accepted)).ToListAsync(ct);
        return new(node, await db.CommunityActionNodeListings.FindAsync([node.Id], ct), rows);
    }

    public async Task PublishAsync(PlanningNode node, string name, string? area, string? themes, CancellationToken ct)
    {
        var listing = await db.CommunityActionNodeListings.FindAsync([node.Id], ct);
        if (listing is null)
        {
            listing = new() { NodeId = node.Id };
            db.CommunityActionNodeListings.Add(listing);
        }
        listing.Name = name.Trim();
        listing.AreaServed = Normalize(area);
        listing.Themes = Normalize(themes);
        await db.SaveChangesAsync(ct);
    }

    public async Task UnlistAsync(Guid id, CancellationToken ct)
    {
        var listing = await db.CommunityActionNodeListings.FindAsync([id], ct);
        if (listing is not null)
        {
            var connections = await db.CommunityActionNodeConnections.Where(link => link.FromId == id || link.ToId == id).ToListAsync(ct);
            db.CommunityActionNodeConnections.RemoveRange(connections);
            db.CommunityActionNodeListings.Remove(listing);
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<string?> RequestAsync(PlanningNode from, Guid to, EconomicConnectionKind kind, CancellationToken ct)
    {
        if (from.Id == to || !Enum.IsDefined(kind)) return "Choose another node and a connection type.";
        if (!await ListedPairAsync(from.Id, to, ct)) return "Both nodes must be listed to connect.";
        if (await db.CommunityActionPlanningNodes.AnyAsync(node => node.Id == to && node.StewardId == from.StewardId, ct))
            return "Choose a node managed by someone else.";
        if (await db.CommunityActionNodeConnections.AnyAsync(link => link.Kind == kind &&
                ((link.FromId == from.Id && link.ToId == to) || (kind != EconomicConnectionKind.Federation && link.FromId == to && link.ToId == from.Id)), ct))
            return "A connection or request already exists for this type.";

        db.CommunityActionNodeConnections.Add(new() { FromId = from.Id, ToId = to, Kind = kind });
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task<bool> AcceptAsync(Guid receiver, Guid sender, EconomicConnectionKind kind, CancellationToken ct)
    {
        if (!await ListedPairAsync(receiver, sender, ct)) return false;
        var connection = await db.CommunityActionNodeConnections.FindAsync([sender, receiver, kind], ct);
        if (connection is null) return false;
        connection.Accepted = true;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task RemoveAsync(Guid node, Guid other, EconomicConnectionKind kind, bool incoming, CancellationToken ct)
    {
        var connection = await db.CommunityActionNodeConnections.FindAsync([incoming ? other : node, incoming ? node : other, kind], ct);
        if (connection is null) return;
        db.CommunityActionNodeConnections.Remove(connection);
        await db.SaveChangesAsync(ct);
    }

    private async Task<bool> ListedPairAsync(Guid first, Guid second, CancellationToken ct) =>
        await db.CommunityActionNodeListings.CountAsync(listing => listing.NodeId == first || listing.NodeId == second, ct) == 2;

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
