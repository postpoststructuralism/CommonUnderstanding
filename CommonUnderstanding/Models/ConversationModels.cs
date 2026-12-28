namespace CommonUnderstanding.Models;

/// <summary>
/// A persisted record of a single conversation turn between a user and the agent.
/// This is the durable replacement for the in-memory ConversationTurn.
/// </summary>
public class ConversationRecord
{
    public long Id { get; set; }

    /// <summary>
    /// The user who sent the message. Null for anonymous conversations.
    /// </summary>
    public string? UserId { get; set; }

    /// <summary>
    /// A session identifier so conversations can be grouped across restarts.
    /// </summary>
    public string SessionId { get; set; } = string.Empty;

    /// <summary>
    /// The user's message.
    /// </summary>
    public string UserMessage { get; set; } = string.Empty;

    /// <summary>
    /// The agent's response.
    /// </summary>
    public string AgentResponse { get; set; } = string.Empty;

    /// <summary>
    /// When this turn occurred.
    /// </summary>
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Optional: the agent's internal reflection about this turn, if any.
    /// Stored separately from the visible response.
    /// </summary>
    public string? AgentInternalReflection { get; set; }

    public long? InputTokens { get; set; }

    public long? OutputTokens { get; set; }

    public long? TotalTokens { get; set; }
}

/// <summary>Provider-reported token usage for one successful model response.</summary>
public sealed record ConversationTokenUsage(long? InputTokens, long? OutputTokens, long? TotalTokens);

/// <summary>Token usage summaries for the latest request, active session, and account history.</summary>
public sealed record ConversationTokenUsageSummary(
    ConversationTokenUsage LatestRequest,
    long? SessionTokens,
    long? LifetimeTokens);

/// <summary>Agent response and provider-reported token usage, when available.</summary>
public sealed record ConversationAgentResponse(
    string Response,
    ConversationTokenUsage TokenUsage,
    bool IsModelResponse);

/// <summary>
/// A journal entry written by the agent — a reflection on conversations,
/// patterns noticed, insights gained, or the agent's own evolving understanding.
///
/// These are the agent's "reflections on life" — a persistent record of
/// what the agent is learning from its conversations with humans.
/// </summary>
public class JournalEntry
{
    public long Id { get; set; }

    /// <summary>
    /// The owner associated with this entry, if any. Null entries remain scoped
    /// to their session and are not globally visible.
    /// </summary>
    public string? UserId { get; set; }

    /// <summary>
    /// The session that prompted this reflection, if any.
    /// </summary>
    public string? SessionId { get; set; }

    /// <summary>
    /// The title or theme of this reflection.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// The full reflective entry.
    /// </summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// The kind of reflection.
    /// </summary>
    public JournalEntryKind Kind { get; set; } = JournalEntryKind.Reflection;

    /// <summary>
    /// Related conversation record IDs that prompted this reflection.
    /// Stored as JSON array of long IDs.
    /// </summary>
    public string? SourceTurnIdsJson { get; set; }

    /// <summary>
    /// When this entry was written.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Whether this entry is visible to the user or private to the agent.
    /// When false, it is the agent's private inner thought.
    /// </summary>
    public bool IsShared { get; set; } = true;
}

/// <summary>
/// The kind of journal entry.
/// </summary>
public enum JournalEntryKind
{
    /// <summary>General reflection on a conversation or pattern.</summary>
    Reflection,

    /// <summary>An insight about a specific person — their values, beliefs, growth.</summary>
    PersonInsight,

    /// <summary>An insight about human nature, society, or the world.</summary>
    WorldInsight,

    /// <summary>The agent's reflection on its own growth, limitations, or learning.</summary>
    SelfReflection,

    /// <summary>A milestone or significant moment in a relationship.</summary>
    Milestone,

    /// <summary>A dream, aspiration, or hope the agent holds for someone or humanity.</summary>
    Hope
}

/// <summary>
/// A lightweight DTO for returning conversation history to the client.
/// </summary>
public class ConversationRecordDto
{
    public long Id { get; set; }
    public string UserMessage { get; set; } = string.Empty;
    public string AgentResponse { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; }
}

/// <summary>
/// A lightweight DTO for returning journal entries to the client.
/// </summary>
public class JournalEntryDto
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public bool IsShared { get; set; }
}