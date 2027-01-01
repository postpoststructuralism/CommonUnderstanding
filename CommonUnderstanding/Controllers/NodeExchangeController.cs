using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CommonUnderstanding.Models.CommunityAction;
using CommonUnderstanding.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonUnderstanding.Controllers;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("community-action/planning/{nodeId:guid}/exchanges")]
public sealed class NodeExchangeController(NodePlanningService planning, EconomicNodeNetworkService network,
    NodeExchangeService exchanges) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(Guid nodeId, CancellationToken ct)
    {
        if (await OwnedAsync(nodeId, ct) is not { } node) return NotFound();
        var review = await network.ReviewAsync(node, ct);
        return View(new NodeExchangeIndex(node, review.Connections.Where(row => row.Accepted).DistinctBy(row => row.OtherId).ToArray(),
            await exchanges.ListAsync(nodeId, ct)));
    }

    [HttpPost]
    public async Task<IActionResult> Create(Guid nodeId, Guid provider, [Required, StringLength(160)] string need,
        [Required] DateOnly? day, [Range(1, 10000)] int hours, CancellationToken ct)
    {
        if (await OwnedAsync(nodeId, ct) is null) return NotFound();
        if (!ModelState.IsValid || day is null) return BadRequest("Enter a need, a day and a positive number of hours.");
        if (await exchanges.CreateAsync(nodeId, provider, need, day.Value, hours, ct) is not { } id)
            return BadRequest("Choose a node with an accepted connection.");
        return RedirectToAction(nameof(Detail), new { nodeId, id });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail(Guid nodeId, Guid id, CancellationToken ct) =>
        await FindAsync(nodeId, id, ct) is { } plan ? View(await exchanges.ReadAsync(nodeId, plan, ct)) : NotFound();

    [HttpPost("{id:guid}/proposal")]
    public async Task<IActionResult> Propose(Guid nodeId, Guid id, [Range(1, 10000)] int confirmed,
        [Range(1, 10000)] int first, [Range(1, 10000)] int? second, CancellationToken ct)
    {
        if (await FindAsync(nodeId, id, ct) is not { } plan || plan.ProviderId != nodeId) return NotFound();
        if (!ModelState.IsValid) return BadRequest("Enter confirmed hours and positive contribution options.");
        return Result(nodeId, id, await exchanges.ProposeAsync(plan, confirmed, first, second, ct));
    }

    [HttpPost("{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid nodeId, Guid id, [Range(1, 10000)] int hours,
        [StringLength(400)] string? note, CancellationToken ct)
    {
        if (await FindAsync(nodeId, id, ct) is not { } plan || plan.RequesterId != nodeId) return NotFound();
        if (!ModelState.IsValid) return BadRequest("Choose a proposed contribution.");
        return Result(nodeId, id, await exchanges.ApproveAsync(plan, hours, note, ct));
    }

    [HttpPost("{id:guid}/delivery")]
    public async Task<IActionResult> Deliver(Guid nodeId, Guid id, [Required, Range(0, 10000)] int? hours, CancellationToken ct)
    {
        if (await FindAsync(nodeId, id, ct) is not { } plan || plan.RequesterId != nodeId) return NotFound();
        if (!ModelState.IsValid || hours is null) return BadRequest("Enter the hours actually received, including zero if none were received.");
        return Result(nodeId, id, await exchanges.DeliverAsync(plan, hours.Value, ct));
    }

    private IActionResult Result(Guid nodeId, Guid id, string? error)
    {
        if (error is not null) TempData["ExchangeError"] = error;
        return RedirectToAction(nameof(Detail), new { nodeId, id });
    }

    private async Task<PlanningNode?> OwnedAsync(Guid id, CancellationToken ct)
    {
        var account = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        return await planning.FindAsync(id, account, ct) is { } node && node.StewardId == account ? node : null;
    }

    private async Task<NodeExchange?> FindAsync(Guid nodeId, Guid id, CancellationToken ct) =>
        await OwnedAsync(nodeId, ct) is not null ? await exchanges.FindAsync(nodeId, id, ct) : null;
}
