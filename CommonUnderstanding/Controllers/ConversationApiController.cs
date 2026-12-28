using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement;
using CommonUnderstanding.Services;

namespace CommonUnderstanding.Controllers;

/// <summary>
/// API endpoints for the conversation shell.
/// The agent processes messages and returns responses.
/// Conversation history is persisted to the database.
/// </summary>
[ApiController]
[Route("api/conversation")]
public class ConversationApiController : ControllerBase
{
    private readonly ConversationAgentService _agent;
    private readonly ConversationPersistenceService _persistence;
    private readonly JournalReflectionService _journal;
    private readonly IFeatureManager _featureManager;
    private readonly ILogger<ConversationApiController> _logger;

    public ConversationApiController(
        ConversationAgentService agent,
        ConversationPersistenceService persistence,
        JournalReflectionService journal,
        IFeatureManager featureManager,
        ILogger<ConversationApiController> logger)
    {
        _agent = agent;
        _persistence = persistence;
        _journal = journal;
        _featureManager = featureManager;
        _logger = logger;
    }

    /// <summary>
    /// Send a message to the conversation agent and receive a response.
    /// </summary>
    [HttpPost("send")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send([FromBody] ConversationMessageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
        {
            return BadRequest(new { error = "Message is required." });
        }

        HttpContext.Session.SetString("ConversationActive", "true");
        var sessionId = HttpContext.Session.Id;
        var userId = GetCurrentUserId();

        var dbHistory = userId is not null
            ? await _persistence.GetUserHistoryAsync(
                userId, maxTurns: 20, cancellationToken: HttpContext.RequestAborted)
            : await _persistence.GetRecentHistoryAsync(
                userId, sessionId, count: 20, cancellationToken: HttpContext.RequestAborted);
        var history = dbHistory
            .Select(r => new ConversationTurn
            {
                UserMessage = r.UserMessage,
                AgentResponse = r.AgentResponse
            })
            .ToList();

        var response = await _agent.RespondAsync(
            request.Message, history,
            userId: userId,
            sessionId: sessionId,
            cancellationToken: HttpContext.RequestAborted);

        return Ok(new { response = response.Response, sessionId, tokenUsage = response.TokenUsage });
    }

    /// <summary>
    /// Get conversation history for the authenticated user or current anonymous session.
    /// </summary>
    [HttpGet("history")]
    public async Task<IActionResult> GetHistory([FromQuery] string? sessionId)
    {
        var userId = GetCurrentUserId();
        var records = userId is not null
            ? await _persistence.GetUserHistoryAsync(
                userId, maxTurns: 20, cancellationToken: HttpContext.RequestAborted)
            : await _persistence.GetSessionHistoryAsync(
                userId, HttpContext.Session.Id, cancellationToken: HttpContext.RequestAborted);
        return Ok(records);
    }

    /// <summary>
    /// Get shared journal entries for the current session.
    /// </summary>
    [HttpGet("journal")]
    public async Task<IActionResult> GetJournal([FromQuery] string? sessionId)
    {
        var entries = await _journal.GetSharedEntriesAsync(
            GetCurrentUserId(), HttpContext.Session.Id, cancellationToken: HttpContext.RequestAborted);
        return Ok(entries);
    }

    /// <summary>
    /// Get a specific journal entry by ID.
    /// </summary>
    [HttpGet("journal/{id:long}")]
    public async Task<IActionResult> GetJournalEntry(long id)
    {
        var entry = await _journal.GetEntryAsync(
            id, GetCurrentUserId(), HttpContext.Session.Id, HttpContext.RequestAborted);
        if (entry == null)
            return NotFound(new { error = "Journal entry not found." });

        return Ok(entry);
    }

    /// <summary>Get recorded conversation token consumption for the current user and session.</summary>
    [HttpGet("token-usage")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<CommonUnderstanding.Models.ConversationTokenUsageSummary>> GetTokenUsage(
        CancellationToken cancellationToken)
    {
        return Ok(await _persistence.GetTokenUsageSummaryAsync(
            GetCurrentUserId(), HttpContext.Session.Id, cancellationToken));
    }

    private string? GetCurrentUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier);
}

public class ConversationMessageRequest
{
    public string Message { get; set; } = string.Empty;
    public string? SessionId { get; set; }
}