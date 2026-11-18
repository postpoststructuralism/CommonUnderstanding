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

        // Resolve session and user identity
        var sessionId = request.SessionId ?? HttpContext.Session.Id;
        var userId = User.Identity?.IsAuthenticated == true ? User.Identity.Name : null;

        // Load history from DB (with in-memory fallback for compatibility)
        var dbHistory = await _persistence.GetSessionHistoryAsync(sessionId);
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
            sessionId: sessionId);

        return Ok(new { response, sessionId });
    }

    /// <summary>
    /// Get conversation history for the current session.
    /// </summary>
    [HttpGet("history")]
    public async Task<IActionResult> GetHistory([FromQuery] string? sessionId)
    {
        var sid = sessionId ?? HttpContext.Session.Id;
        var records = await _persistence.GetSessionHistoryAsync(sid);
        return Ok(records);
    }

    /// <summary>
    /// Get shared journal entries for the current session.
    /// </summary>
    [HttpGet("journal")]
    public async Task<IActionResult> GetJournal([FromQuery] string? sessionId)
    {
        var sid = sessionId ?? HttpContext.Session.Id;
        var entries = await _journal.GetSharedEntriesAsync(sid);
        return Ok(entries);
    }

    /// <summary>
    /// Get a specific journal entry by ID.
    /// </summary>
    [HttpGet("journal/{id:long}")]
    public async Task<IActionResult> GetJournalEntry(long id)
    {
        var entry = await _journal.GetEntryAsync(id);
        if (entry == null)
            return NotFound(new { error = "Journal entry not found." });

        return Ok(entry);
    }
}

public class ConversationMessageRequest
{
    public string Message { get; set; } = string.Empty;
    public string? SessionId { get; set; }
}