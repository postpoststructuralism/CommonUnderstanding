using CommonUnderstanding.Data;
using CommonUnderstanding.Models.CommunityAction;
using Microsoft.EntityFrameworkCore;

namespace CommonUnderstanding.Services;

public sealed class NodePlanningService(ApplicationDbContext db, TimeProvider clock)
{
    public Task<List<PlanningNode>> ListAsync(string accountId, CancellationToken ct) =>
        VisibleNodes(accountId).OrderBy(node => node.Name).ToListAsync(ct);

    public Task<PlanningNode?> FindAsync(Guid id, string accountId, CancellationToken ct) =>
        VisibleNodes(accountId).SingleOrDefaultAsync(node => node.Id == id, ct);

    public async Task SaveDraftAsync(PlanningNode node, EditNodeDraft input, CancellationToken ct)
    {
        db.Attach(node);
        node.Name = input.Name.Trim();
        node.Purpose = OptionalText(input.Purpose);
        node.AreaServed = OptionalText(input.AreaServed);
        node.Themes = OptionalText(input.Themes);
        node.Needs = OptionalText(input.Needs);
        node.Contributions = OptionalText(input.Contributions);
        await db.SaveChangesAsync(ct);
    }

    private static string? OptionalText(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public async Task<PlanningWorkspace> ReadAsync(PlanningNode node, string accountId, CreateNodeWorkItem input, CancellationToken ct)
    {
        var work = await db.CommunityActionNodeWork.AsNoTracking().Where(item => item.NodeId == node.Id)
            .OrderBy(item => item.StartsOn).ThenBy(item => item.RecordedAtUtc).ToListAsync(ct);
        var ids = work.Where(item => item.PublicEvidenceId.HasValue).Select(item => item.PublicEvidenceId!.Value).Distinct().ToArray();
        var evidence = await PublicEvidence().Where(item => ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.Title, ct);
        return new(node, node.StewardId == accountId, work, evidence, input);
    }

    public async Task<Guid?> CreateAsync(CreatePlanningNode input, string accountId, CancellationToken ct)
    {
        string? readerId = null;
        if (!string.IsNullOrWhiteSpace(input.ReaderUsername))
        {
            var username = input.ReaderUsername.Trim().ToLowerInvariant();
            readerId = await db.UserAccounts.Where(account => account.Username == username && account.IsActive
                    && !account.IsServiceAccount && account.Id != accountId)
                .Select(account => account.Id).SingleOrDefaultAsync(ct);
            if (readerId is null)
                return null;
        }

        var node = new PlanningNode { Name = input.Name.Trim(), StewardId = accountId, ReaderId = readerId };
        db.CommunityActionPlanningNodes.Add(node);
        await db.SaveChangesAsync(ct);
        return node.Id;
    }

    public async Task<string?> AddWorkAsync(PlanningNode node, CreateNodeWorkItem input, CancellationToken ct)
    {
        if (input.StartsOn is { } start && input.EndsOn is { } end && end < start)
            return "The end date must be on or after the start date.";
        if (input.DependsOnId is { } dependency && !await db.CommunityActionNodeWork
                .AnyAsync(item => item.Id == dependency && item.NodeId == node.Id, ct))
            return "Choose a dependency from this workspace.";
        Guid? evidenceId = null;
        if (!string.IsNullOrWhiteSpace(input.PublicEvidenceLink))
        {
            if (!Uri.TryCreate(input.PublicEvidenceLink.Trim(), UriKind.Absolute, out var link)
                || link.Scheme is not ("https" or "http") || link.Segments.Length != 4
                || !link.AbsolutePath.StartsWith("/SocialView/Detail/", StringComparison.OrdinalIgnoreCase)
                || !Guid.TryParse(link.Segments[^1].TrimEnd('/'), out var linkedId))
                return "Paste a link to a public Common Understanding contribution.";
            evidenceId = linkedId;
        }
        if (evidenceId is { } evidence)
        {
            if (string.IsNullOrWhiteSpace(input.Assumption))
                return "Add a note about why this link is useful.";
            if (!await PublicEvidence().AnyAsync(item => item.Id == evidence, ct))
                return "That contribution is not available as public evidence.";
        }

        db.CommunityActionNodeWork.Add(new NodeWorkItem
        {
            NodeId = node.Id, Objective = input.Objective.Trim(), SuccessMeasure = input.SuccessMeasure?.Trim(),
            StartsOn = input.StartsOn, EndsOn = input.EndsOn, DependsOnId = input.DependsOnId, Assumption = input.Assumption?.Trim(),
            PublicEvidenceId = evidenceId, RecordedAtUtc = clock.GetUtcNow().UtcDateTime
        });
        await db.SaveChangesAsync(ct);
        return null;
    }

    private IQueryable<PlanningNode> VisibleNodes(string accountId) => db.CommunityActionPlanningNodes.AsNoTracking()
        .Where(node => node.StewardId == accountId || node.ReaderId == accountId);

    private IQueryable<Models.Social.SocialArgument> PublicEvidence() => db.SocialArguments.AsNoTracking()
        .Where(item => item.IsPublic && !item.IsShadowBanned);
}
