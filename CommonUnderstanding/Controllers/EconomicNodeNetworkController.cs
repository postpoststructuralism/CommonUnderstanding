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
[Route("community-action/planning")]
public sealed class EconomicNodeNetworkController(NodePlanningService planning, EconomicNodeNetworkService network) : Controller
{
    private string Account => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet("directory")]
    public async Task<IActionResult> Directory([StringLength(160)] string? area, [StringLength(200)] string? theme, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest("Search by a shorter area or theme.");
        return View(await network.BrowseAsync(Account, area, theme, ct));
    }

    [HttpGet("{id:guid}/connections")]
    public async Task<IActionResult> Connections(Guid id, CancellationToken ct) =>
        await OwnedAsync(id, ct) is { } node ? View(await network.ReviewAsync(node, ct)) : NotFound();

    [HttpPost("{id:guid}/publish")]
    public async Task<IActionResult> Publish(Guid id, [Required, StringLength(120)] string name,
        [StringLength(160)] string? area, [StringLength(200)] string? themes, CancellationToken ct)
    {
        if (await OwnedAsync(id, ct) is not { } node) return NotFound();
        if (!ModelState.IsValid) return BadRequest("Enter a name and keep the area and themes within their displayed limits.");
        await network.PublishAsync(node, name, area, themes, ct);
        return RedirectToAction(nameof(Connections), new { id });
    }

    [HttpPost("{id:guid}/unlist")]
    public async Task<IActionResult> Unlist(Guid id, CancellationToken ct)
    {
        if (await OwnedAsync(id, ct) is null) return NotFound();
        await network.UnlistAsync(id, ct);
        return RedirectToAction(nameof(Connections), new { id });
    }

    [HttpPost("connections/request")]
    public async Task<IActionResult> RequestConnection(Guid id, Guid other, EconomicConnectionKind kind, CancellationToken ct)
    {
        if (await OwnedAsync(id, ct) is not { } node) return NotFound();
        if (!ModelState.IsValid) return BadRequest("Choose a node and connection type.");
        TempData["ConnectionMessage"] = await network.RequestAsync(node, other, kind, ct) ?? "Connection request sent.";
        return RedirectToAction(nameof(Connections), new { id });
    }

    [HttpPost("{id:guid}/connections/accept")]
    public async Task<IActionResult> Accept(Guid id, Guid other, EconomicConnectionKind kind, CancellationToken ct)
    {
        if (await OwnedAsync(id, ct) is null) return NotFound();
        if (!ModelState.IsValid || !await network.AcceptAsync(id, other, kind, ct)) return NotFound("Incoming request not found.");
        return RedirectToAction(nameof(Connections), new { id });
    }

    [HttpPost("{id:guid}/connections/remove")]
    public async Task<IActionResult> Remove(Guid id, Guid other, EconomicConnectionKind kind, bool incoming, CancellationToken ct)
    {
        if (await OwnedAsync(id, ct) is null) return NotFound();
        if (!ModelState.IsValid) return BadRequest("Invalid connection.");
        await network.RemoveAsync(id, other, kind, incoming, ct);
        return RedirectToAction(nameof(Connections), new { id });
    }

    private async Task<PlanningNode?> OwnedAsync(Guid id, CancellationToken ct) =>
        await planning.FindAsync(id, Account, ct) is { } node && node.StewardId == Account ? node : null;
}
