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
public sealed class NodePlanningController(NodePlanningService planning) : Controller
{
    private string AccountId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await planning.ListAsync(AccountId, ct));

    [HttpGet("new")]
    public IActionResult Create() => View(new CreatePlanningNode());

    [HttpPost("new")]
    public async Task<IActionResult> Create(CreatePlanningNode input, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(input);
        if (await planning.CreateAsync(input, AccountId, ct) is { } id)
            return RedirectToAction(nameof(Draft), new { id });

        ModelState.AddModelError(nameof(input.ReaderUsername), "Enter the username of another active CU account.");
        return View(input);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Draft(Guid id, CancellationToken ct) =>
        await planning.FindAsync(id, AccountId, ct) is { } node
            ? View(new NodeDraft(id, node.StewardId == AccountId, EditNodeDraft.From(node))) : NotFound();

    [HttpPost("{id:guid}")]
    public async Task<IActionResult> Draft(Guid id, [Bind(Prefix = "Profile")] EditNodeDraft input, CancellationToken ct)
    {
        if (await planning.FindAsync(id, AccountId, ct) is not { } node) return NotFound();
        if (node.StewardId != AccountId) return StatusCode(StatusCodes.Status403Forbidden);
        if (!ModelState.IsValid) return View(new NodeDraft(id, true, input));

        await planning.SaveDraftAsync(node, input, ct);
        TempData["NodeDraftSaved"] = true;
        return RedirectToAction(nameof(Draft), new { id });
    }

    [HttpGet("{id:guid}/work")]
    public async Task<IActionResult> Workspace(Guid id, CancellationToken ct) =>
        await planning.FindAsync(id, AccountId, ct) is { } node
            ? View(await planning.ReadAsync(node, AccountId, new(), ct)) : NotFound();

    [HttpPost("{id:guid}/work")]
    public async Task<IActionResult> AddWork(Guid id, [Bind(Prefix = "Input")] CreateNodeWorkItem input, CancellationToken ct)
    {
        if (await planning.FindAsync(id, AccountId, ct) is not { } node) return NotFound();
        if (node.StewardId != AccountId) return StatusCode(StatusCodes.Status403Forbidden);

        if (ModelState.IsValid)
        {
            var error = await planning.AddWorkAsync(node, input, ct);
            if (error is null) return RedirectToAction(nameof(Workspace), new { id });
            ModelState.AddModelError(string.Empty, error);
        }

        return View(nameof(Workspace), await planning.ReadAsync(node, AccountId, input, ct));
    }
}
