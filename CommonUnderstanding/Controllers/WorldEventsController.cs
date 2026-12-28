using System.Security.Claims;
using CommonUnderstanding.Authentication;
using CommonUnderstanding.Services.News;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonUnderstanding.Controllers;

[Authorize]
[Route("world-events")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WorldEventsController(WorldEventsSnapshot snapshot, IConfiguration configuration) : Controller
{
    [HttpGet]
    [RetryAccountValidationWhileSqlResumes]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (!CanRead())
        {
            return NotFound();
        }

        var edition = await snapshot.ReadAsync(cancellationToken);
        if (edition is null)
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }

        return View(edition);
    }

    [HttpGet("story/{id}")]
    [RetryAccountValidationWhileSqlResumes]
    public async Task<IActionResult> Story(string id, CancellationToken cancellationToken)
    {
        if (!CanRead()) return NotFound();
        var edition = await snapshot.ReadAsync(cancellationToken);
        if (edition is null) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        var story = edition.Events.FirstOrDefault(card => card.StoryId == id);
        return story is null ? NotFound() : View(story);
    }

    [HttpGet("mine")]
    [RetryAccountValidationWhileSqlResumes]
    public async Task<IActionResult> Mine([FromServices] PersonalEventMap map, CancellationToken ct)
    {
        if (!CanRead()) return NotFound();
        ViewData["Edition"] = await snapshot.ReadAsync(ct);
        return View(await map.ReadAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, ct));
    }

    [HttpGet("mine/export")]
    [RetryAccountValidationWhileSqlResumes]
    public async Task<IActionResult> Export([FromServices] PersonalEventMap map, CancellationToken ct)
    {
        if (!CanRead()) return NotFound();
        var positions = await map.ReadAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, ct);
        return File(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(positions), "application/json", "my-perspectives.json");
    }

    [HttpPost("story/{id}/save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string id, [FromForm] string revision, [FromForm] int number,
        [FromForm] string stance, [FromForm] string? condition, [FromForm] string? bridge,
        [FromServices] PersonalEventMap map, CancellationToken ct)
    {
        if (!CanRead()) return NotFound();
        var edition = await snapshot.ReadAsync(ct);
        if (edition is null) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        var story = edition.Events.FirstOrDefault(card => card.StoryId == id);
        if (story is null || PersonalEventMap.Revision(story) != revision)
            return Conflict("This story has changed. Reload it and check the proposition before saving.");
        try
        {
            await map.SaveAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, story, number, stance, condition, bridge, ct);
        }
        catch (ArgumentException) { return BadRequest("Check your selected proposition and position."); }
        return RedirectToAction(nameof(Mine));
    }

    [HttpPost("mine/{id:long}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(long id, [FromServices] PersonalEventMap map, CancellationToken ct)
    {
        if (!CanRead() || !await map.DeleteAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, id, ct)) return NotFound();
        return RedirectToAction(nameof(Mine));
    }

    [HttpGet("monitor")]
    [RetryAccountValidationWhileSqlResumes]
    public async Task<IActionResult> Monitor(CancellationToken cancellationToken)
    {
        if (!CanRead() || !CanMonitor(configuration, User)) return NotFound();
        var edition = await snapshot.ReadAsync(cancellationToken);
        if (edition?.Progress is null) Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return View(edition);
    }

    public static bool CanMonitor(IConfiguration configuration, ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } id &&
        string.Equals(id, configuration["WorldEvents:OwnerAccountId"], StringComparison.Ordinal);

    private bool CanRead() => configuration.GetValue<bool>("WorldEvents:Enabled") &&
        !string.IsNullOrWhiteSpace(User.FindFirstValue(ClaimTypes.NameIdentifier));
}
