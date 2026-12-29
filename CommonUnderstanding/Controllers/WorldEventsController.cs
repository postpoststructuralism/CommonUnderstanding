using System.Security.Claims;
using System.Globalization;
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
    public async Task<IActionResult> Index(CancellationToken cancellationToken, int p = 1, string? q = null)
    {
        if (!CanRead())
        {
            return NotFound();
        }

        if (configuration.GetValue("WorldEvents:BriefingDefault", true) && !Request.Query.ContainsKey("p") &&
            !Request.Query.ContainsKey("q") && p == 1 && q is null)
            return RedirectToAction(nameof(Briefing));
        return await Articles(cancellationToken, p, q);
    }

    [HttpGet("briefing")]
    [RetryAccountValidationWhileSqlResumes]
    public async Task<IActionResult> Briefing([FromServices] BriefingPreferenceStore preferences, CancellationToken ct)
    {
        if (!CanRead()) return NotFound();
        var edition = await snapshot.ReadAsync(ct);
        if (edition is null)
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return View();
        }
        var settings = await preferences.ReadAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, ct);
        return View(BriefingPage.Create(edition, settings, DateTimeOffset.UtcNow));
    }

    [HttpPost("briefing/preferences")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePreferences([FromServices] BriefingPreferenceStore preferences,
        [FromForm] string? interests, [FromForm] string? expertise, CancellationToken ct)
    {
        if (!CanRead()) return NotFound();
        if (!ModelState.IsValid || interests is { Length: > 300 } || expertise is { Length: > 300 })
            return BadRequest("Use at most 300 characters per field.");
        await preferences.SaveAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, interests ?? "", expertise ?? "", ct);
        return RedirectToAction(nameof(Briefing), null, null, "for-you");
    }

    [HttpGet("articles")]
    [RetryAccountValidationWhileSqlResumes]
    public async Task<IActionResult> Articles(CancellationToken cancellationToken, int p = 1, string? q = null)
    {
        if (!CanRead()) return NotFound();
        if (!ModelState.IsValid || p < 1 || q is { Length: > 200 }) return BadRequest();
        var edition = await snapshot.ReadAsync(cancellationToken);
        if (edition is null)
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return View("Index");
        }

        const int pageSize = 30;
        var query = q?.Trim() ?? "";
        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        var matches = edition.Events.Where(story =>
        {
            if (terms.Length == 0) return true;
            var text = string.Join(' ', story.Sources.SelectMany(source => new[] { source.Headline, source.Outlet })
                .Prepend(story.ReviewedSummary ?? "").Prepend(story.Title));
            return terms.All(term => compare.IndexOf(text, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
        }).OrderByDescending(story => story.PublishedAt ?? story.IndexedAt).ToArray();
        var pages = Math.Max(1, (matches.Length + pageSize - 1) / pageSize);
        var page = Math.Min(p, pages);
        var recent = edition.Events.Count(story => story.PublishedAt is { } published &&
            published <= edition.GeneratedAt && edition.GeneratedAt - published <= TimeSpan.FromDays(1));
        return View("Index", new WorldEventsListing(edition.GeneratedAt, edition.Events.Max(story => story.PublishedAt),
            edition.Events.Count, recent, query, page, pages, matches.Length,
            matches.Skip((page - 1) * pageSize).Take(pageSize).ToArray(),
            edition.Events.Count(story => story.Mode == "indexed")));
    }

    [HttpGet("story/{id}")]
    [RetryAccountValidationWhileSqlResumes]
    public async Task<IActionResult> Story(string id, CancellationToken cancellationToken)
    {
        if (!CanRead()) return NotFound();
        var edition = await snapshot.ReadAsync(cancellationToken);
        if (edition is null) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        var story = edition.Events.FirstOrDefault(card => card.StoryId == id);
        return story is null || story.Mode == "indexed" ? NotFound() : View(story);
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
        [FromServices] PersonalEventMap map, CancellationToken ct, [FromForm] string? reflection = null)
    {
        if (!CanRead()) return NotFound();
        var edition = await snapshot.ReadAsync(ct);
        if (edition is null) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        var story = edition.Events.FirstOrDefault(card => card.StoryId == id);
        if (story is null || PersonalEventMap.Revision(story) != revision)
            return Conflict("This story has changed. Reload it and check the proposition before saving.");
        try
        {
            await map.SaveAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, story, number, stance, condition, bridge, ct, reflection);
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
