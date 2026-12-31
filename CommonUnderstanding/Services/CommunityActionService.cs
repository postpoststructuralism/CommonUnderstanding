using CommonUnderstanding.Data;
using CommonUnderstanding.Models.CommunityAction;
using Microsoft.EntityFrameworkCore;

namespace CommonUnderstanding.Services;

public sealed class CommunityActionService(ApplicationDbContext db)
{
    public async Task<MatchingOverview> ReadMatchingOverviewAsync(CancellationToken ct)
    {
        return await db.CommunityActionRequests.GroupBy(_ => 1)
            .Select(group => new MatchingOverview(group.Count(),
                group.Count(request => request.AcceptedAccountId != null),
                group.Count(request => request.Closed && request.AcceptedAccountId != null),
                group.Count(request => request.HelpDelivered)))
            .SingleOrDefaultAsync(ct) ?? new MatchingOverview(0, 0, 0, 0);
    }

    public Task<TransitionIntake?> ReadIntakeAsync(string accountId, CancellationToken ct) =>
        db.CommunityActionIntakes.AsNoTracking().SingleOrDefaultAsync(intake => intake.AccountId == accountId, ct);

    public async Task SaveIntakeAsync(string accountId, TransitionIntakeInput input, WorkSituation situation, WorkUrgency urgency, CancellationToken ct)
    {
        var intake = await db.CommunityActionIntakes.FindAsync([accountId], ct);
        if (intake is null)
        {
            intake = new TransitionIntake { AccountId = accountId };
            db.CommunityActionIntakes.Add(intake);
        }
        intake.Situation = situation;
        intake.Urgency = urgency;
        intake.PreviousRole = input.PreviousRole?.Trim();
        intake.Skills = input.Skills.Trim();
        intake.Location = input.Location?.Trim();
        intake.Interests = input.Interests?.Trim();
        intake.Remote = input.Remote;
        intake.OpenToCooperatives = input.OpenToCooperatives;
        intake.OpenToTimeBanking = input.OpenToTimeBanking;
        await db.SaveChangesAsync(ct);
    }

    public Task<List<ActionRequest>> ListAsync(CancellationToken ct, bool offers = false) => db.CommunityActionRequests
        .AsNoTracking().Where(request => request.IsOffer == offers)
        .OrderByDescending(request => request.Id).Take(50).ToListAsync(ct);

    public async Task<ActionRequest?> ReadAsync(int id, string accountId, CancellationToken ct)
    {
        var request = await db.CommunityActionRequests.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (request is null) return null;
        var isOwner = request.OwnerId == accountId;
        request.Responses = await db.Set<ActionResponse>().AsNoTracking()
            .Where(response => response.RequestId == id && (isOwner || response.AccountId == accountId))
            .OrderBy(response => response.DisplayName).ToListAsync(ct);
        return request;
    }

    public async Task<int> CreateAsync(ActionRequestInput input, string accountId, CancellationToken ct, bool offer = false)
    {
        var request = new ActionRequest
        {
            OwnerId = accountId, Title = input.Title.Trim(), Description = input.Description.Trim(),
            Location = input.Location?.Trim(), IsOffer = offer
        };
        db.CommunityActionRequests.Add(request);
        await db.SaveChangesAsync(ct);
        return request.Id;
    }

    public Task<ChangeResult> RespondAsync(int id, string accountId, string displayName, CancellationToken ct) =>
        ChangeAsync(id, request =>
        {
            if (request.OwnerId == accountId) return ChangeResult.Forbidden;
            if (request.Closed || request.AcceptedAccountId != null ||
                request.Responses.Any(response => response.AccountId == accountId)) return ChangeResult.Conflict;
            request.Responses.Add(new ActionResponse { AccountId = accountId, DisplayName = displayName });
            return ChangeResult.Saved;
        }, ct);

    public Task<ChangeResult> AcceptAsync(int id, string ownerId, string responderId, CancellationToken ct) =>
        ChangeAsync(id, request =>
        {
            if (request.OwnerId != ownerId) return ChangeResult.Forbidden;
            if (request.Closed || request.AcceptedAccountId != null ||
                !request.Responses.Any(response => response.AccountId == responderId)) return ChangeResult.Conflict;
            request.AcceptedAccountId = responderId;
            return ChangeResult.Saved;
        }, ct);

    public Task<ChangeResult> CloseAsync(int id, string ownerId, CancellationToken ct, bool delivered = false) =>
        ChangeAsync(id, request =>
        {
            if (request.OwnerId != ownerId) return ChangeResult.Forbidden;
            if (request.Closed || (delivered && request.AcceptedAccountId is null)) return ChangeResult.Conflict;
            request.Closed = true;
            request.HelpDelivered = delivered;
            return ChangeResult.Saved;
        }, ct);

    private async Task<ChangeResult> ChangeAsync(int id, Func<ActionRequest, ChangeResult> change, CancellationToken ct)
    {
        var request = await db.CommunityActionRequests.Include(item => item.Responses)
            .SingleOrDefaultAsync(item => item.Id == id, ct);
        if (request is null) return ChangeResult.NotFound;
        var result = change(request);
        if (result != ChangeResult.Saved) return result;

        request.Revision++;
        try
        {
            await db.SaveChangesAsync(ct);
            return ChangeResult.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            return ChangeResult.Conflict;
        }
    }

    public enum ChangeResult { Saved, NotFound, Forbidden, Conflict }
}
