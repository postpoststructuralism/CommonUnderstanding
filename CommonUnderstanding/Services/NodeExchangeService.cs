using CommonUnderstanding.Data;
using CommonUnderstanding.Models.CommunityAction;
using Microsoft.EntityFrameworkCore;

namespace CommonUnderstanding.Services;

public sealed class NodeExchangeService(ApplicationDbContext db, ILogger<NodeExchangeService> logger)
{
    public Task<List<NodeExchange>> ListAsync(Guid node, CancellationToken ct) => Plans(node).AsNoTracking()
        .OrderByDescending(plan => plan.Day).ThenBy(plan => plan.Id).ToListAsync(ct);

    public Task<NodeExchange?> FindAsync(Guid node, Guid id, CancellationToken ct) =>
        Plans(node).SingleOrDefaultAsync(plan => plan.Id == id, ct);

    public async Task<NodeExchangeDetail> ReadAsync(Guid node, NodeExchange plan, CancellationToken ct)
    {
        var capacity = await CapacityAsync(plan, ct);
        return new(plan, node, capacity?.Confirmed ?? 0, capacity?.Allocated ?? 0,
            await ConnectedAsync(plan.RequesterId, plan.ProviderId, ct));
    }

    public async Task<Guid?> CreateAsync(Guid requester, Guid provider, string need, DateOnly day, int hours, CancellationToken ct)
    {
        if (!await ConnectedAsync(requester, provider, ct)) return null;
        var plan = new NodeExchange { RequesterId = requester, ProviderId = provider, Need = need.Trim(), Day = day, Needed = hours };
        db.CommunityActionNodeExchanges.Add(plan);
        await db.SaveChangesAsync(ct);
        return plan.Id;
    }

    public async Task<string?> ProposeAsync(NodeExchange plan, int confirmed, int first, int? second, CancellationToken ct)
    {
        if (plan.FirstOption.HasValue || !await ConnectedAsync(plan.RequesterId, plan.ProviderId, ct))
            return "Only a connected node can make the initial proposal.";
        if (first > plan.Needed || second > plan.Needed || second == first)
            return "Enter different options that do not exceed the hours requested.";

        var capacity = await CapacityAsync(plan, ct);
        if (capacity is not null && capacity.Confirmed != confirmed)
            return $"This node already confirmed {capacity.Confirmed} hours for that day. Use that total.";
        if (first > confirmed && (second is null || second > confirmed))
            return "At least one option must fit within confirmed capacity.";
        var isNewCapacity = capacity is null;
        if (isNewCapacity)
            db.CommunityActionVolunteerCapacity.Add(new() { NodeId = plan.ProviderId, Day = plan.Day, Confirmed = confirmed });
        plan.FirstOption = first;
        plan.SecondOption = second;
        plan.Version = Guid.NewGuid();
        try
        {
            return await SaveAsync(ct);
        }
        catch (DbUpdateException ex) when (isNewCapacity && ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 })
        {
            logger.LogInformation("Another proposal already created capacity for node {NodeId} on {Day}", plan.ProviderId, plan.Day);
            return "Capacity changed while saving. Reload and use the confirmed total.";
        }
    }

    public async Task<string?> ApproveAsync(NodeExchange plan, int hours, string? note, CancellationToken ct)
    {
        if (plan.Committed.HasValue || (hours != plan.FirstOption && hours != plan.SecondOption)
            || !await ConnectedAsync(plan.RequesterId, plan.ProviderId, ct))
            return "That proposal is no longer available for approval.";
        var capacity = await CapacityAsync(plan, ct);
        if (capacity is null || hours > capacity.Confirmed - capacity.Allocated)
            return "Not enough confirmed hours remain. No hours were committed.";
        capacity.Allocated += hours;
        capacity.Version = Guid.NewGuid();
        plan.Committed = hours;
        plan.DecisionNote = note?.Trim();
        plan.Version = Guid.NewGuid();
        return await SaveAsync(ct);
    }

    public async Task<string?> DeliverAsync(NodeExchange plan, int hours, CancellationToken ct)
    {
        if (plan.Delivered.HasValue || plan.Committed is not { } committed || hours > committed)
            return "Record delivery once, for no more than the agreed hours.";
        plan.Delivered = hours;
        plan.Version = Guid.NewGuid();
        return await SaveAsync(ct);
    }

    private IQueryable<NodeExchange> Plans(Guid node) => db.CommunityActionNodeExchanges
        .Where(plan => plan.RequesterId == node || plan.ProviderId == node);

    private Task<bool> ConnectedAsync(Guid first, Guid second, CancellationToken ct) =>
        db.CommunityActionNodeConnections.AnyAsync(link => link.Accepted &&
            ((link.FromId == first && link.ToId == second) || (link.FromId == second && link.ToId == first)), ct);

    private async Task<NodeVolunteerCapacity?> CapacityAsync(NodeExchange plan, CancellationToken ct) =>
        await db.CommunityActionVolunteerCapacity.FindAsync([plan.ProviderId, plan.Day], ct);

    private async Task<string?> SaveAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); return null; }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogInformation("Concurrent update rejected for a Community Action exchange");
            return "Another update was saved first. Reload and review the current options.";
        }
    }
}
