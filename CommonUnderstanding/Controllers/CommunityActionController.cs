using System.Security.Claims;
using CommonUnderstanding.Models.CommunityAction;
using CommonUnderstanding.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static CommonUnderstanding.Services.CommunityActionService;

namespace CommonUnderstanding.Controllers;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("community-action")]
public sealed class CommunityActionController(CommunityActionService board) : Controller
{
    private string AccountId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await board.ListAsync(ct));

    [HttpGet("economy")]
    public IActionResult Economy() => View();

    [HttpGet("economy/viability")]
    public IActionResult Viability([FromQuery] int population = 10000) =>
        View(new ViabilityScenario(Math.Clamp(population, 1000, 1_000_000), EconomyCatalog.Source.Professions));

    [HttpGet("economy/supply-chains")]
    public IActionResult SupplyChains() => View(EconomyCatalog.Source.Chains);

    [HttpGet("economy/supply-chains/{code}")]
    public IActionResult SupplyChain(string code) =>
        EconomyCatalog.Source.Chains.FirstOrDefault(chain => string.Equals(chain.Code, code, StringComparison.OrdinalIgnoreCase)) is { } chain
            ? View(chain) : NotFound();

    [HttpGet("network")]
    public IActionResult Network() => View(EconomyCatalog.Nodes);

    [HttpGet("network/{slug}")]
    public IActionResult Node(string slug)
    {
        var nodes = EconomyCatalog.Nodes;
        var node = nodes.FirstOrDefault(item => item.Slug == slug);
        return node is null ? NotFound() : View(new NetworkNodeDetail(node,
            nodes.FirstOrDefault(item => item.Slug == node.ParentSlug), nodes.Where(item => item.ParentSlug == node.Slug).ToList()));
    }

    [HttpGet("economy/matching")]
    public async Task<IActionResult> Matching(CancellationToken ct) => View(await board.ReadMatchingOverviewAsync(ct));

    [HttpGet("transition")]
    public async Task<IActionResult> Transition(CancellationToken ct) =>
        View((await board.ReadIntakeAsync(AccountId, ct))?.ToInput() ?? new TransitionIntakeInput());

    [HttpPost("transition")]
    public async Task<IActionResult> Transition(TransitionIntakeInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid || input.Situation is not { } situation || input.Urgency is not { } urgency)
            return View(input);
        await board.SaveIntakeAsync(AccountId, input, situation, urgency, ct);
        return RedirectToAction(nameof(StarterPlan));
    }

    [HttpGet("transition/plan")]
    public async Task<IActionResult> StarterPlan(CancellationToken ct) =>
        await board.ReadIntakeAsync(AccountId, ct) is { } intake ? View(intake) : RedirectToAction(nameof(Transition));

    [HttpGet("new")]
    public IActionResult Create() => View(new ActionRequestInput());

    [HttpPost("new")]
    public async Task<IActionResult> Create(ActionRequestInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(input);
        var id = await board.CreateAsync(input, AccountId, ct);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct) =>
        await board.ReadAsync(id, AccountId, ct) is { } request ? View(request) : NotFound();

    [HttpPost("{id:int}/respond")]
    public async Task<IActionResult> Respond(int id, CancellationToken ct)
    {
        var displayName = User.Identity?.Name ?? "Member";
        return AfterChange(id, await board.RespondAsync(id, AccountId, displayName[..Math.Min(120, displayName.Length)], ct));
    }

    [HttpPost("{id:int}/accept")]
    public async Task<IActionResult> Accept(int id, string responderId, CancellationToken ct) =>
        AfterChange(id, await board.AcceptAsync(id, AccountId, responderId, ct));

    [HttpPost("{id:int}/close")]
    public async Task<IActionResult> Close(int id, CancellationToken ct) =>
        AfterChange(id, await board.CloseAsync(id, AccountId, ct));

    private IActionResult AfterChange(int id, ChangeResult result)
    {
        if (result == ChangeResult.NotFound) return NotFound();
        if (result == ChangeResult.Forbidden) return Forbid();
        if (result == ChangeResult.Conflict)
            TempData["CommunityActionError"] = "That action is no longer available. Check the current request below.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
