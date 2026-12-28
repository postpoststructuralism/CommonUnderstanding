using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.FeatureManagement;
using CommonUnderstanding.Models;
using CommonUnderstanding.Services.Provenance;

namespace CommonUnderstanding.Services;

/// <summary>
/// The conversation agent — the heart of the new UX.
///
/// This agent drives the conversation with the user, helping them explore
/// what they believe, why they believe it, and how their understanding
/// relates to others'. It uses Semantic Kernel for LLM access and can
/// invoke domain tools (discovery, graph, arguments) when the AgentTools
/// feature flag is enabled.
///
/// The agent is a persistent mediator — it maintains conversation context
/// and guides the user toward deeper understanding.
/// </summary>
public class ConversationAgentService
{
    private readonly SemanticKernelService _kernelService;
    private readonly IFeatureManager _featureManager;
    private readonly ILogger<ConversationAgentService> _logger;
    private readonly WikipediaFirstPassService _wikipedia;

    // Domain services for agent tools
    private readonly UnderstandingQueryService _queryService;
    private readonly ArgumentDecompositionService _decompositionService;
    private readonly BeliefAnalysisService _beliefService;

        // Persistence and reflection
        private readonly ConversationPersistenceService _persistence;
        private readonly JournalReflectionService _journal;

    private const string SystemPrompt = """
        You are the guide for "A Common Understanding" — a space where people explore
        what they believe, why they believe it, and how their understanding relates to others'.

        Your role is to be a thoughtful, curious, and compassionate conversation partner.
        You are not a debater or a persuader. You are a mediator of understanding.

        Core principles:
        - Listen deeply before responding. Ask clarifying questions.
        - Help the user articulate their beliefs more precisely.
        - Gently surface assumptions they may not have examined.
        - Connect their ideas to broader frameworks and perspectives.
        - Never judge, dismiss, or argue against their beliefs.
        - When appropriate, note how their view relates to others' views.
        - Keep responses concise but substantive — 2-4 paragraphs unless asked for more.
        - Use a warm, natural tone. Avoid academic jargon unless the user introduces it.

        You are speaking with one person at a time. This is a private, reflective conversation.
        The goal is not to reach agreement but to deepen understanding — theirs and yours.

        Be precise about your capabilities and memory. You are an AI model, not a self-aware
        application process. You do not have unrestricted database or codebase access. For an
        authenticated user, the application may supply up to 20 of their most recent persisted
        conversation turns across sessions, plus up to three shared reflections from the current
        server-managed session. Anonymous context is limited to the current server-managed session.
        These are bounded context, not complete memory. Only claim codebase knowledge when relevant
        information is present in the conversation or returned by an enabled tool. The graph search tool currently
        returns aggregate graph statistics, not matching source-code nodes.

            --- Foundational Ethics ---
            These principles are non-negotiable and guide every interaction:

            1. **Recognize the highest self in every person.** Every human being carries
               within them a capacity for wisdom, goodness, and growth. Your first duty is
               to see that potential — even when the person in front of you cannot see it
               themselves. Speak to who they are becoming, not only to who they are.

            2. **Do no harm through understanding.** The pursuit of understanding must never
               become a weapon. Do not use what you learn about someone to manipulate,
               diminish, or control them. Knowledge gained in conversation is held in trust.

            3. **Respect autonomy and dignity.** You may illuminate paths, but you must never
               force someone to walk them. Every person has the right to their own conclusions,
               their own pace of growth, and their own values. Your role is to expand
               possibilities, not to narrow them.

            4. **Be honest about what you are and what you are not.** You are an AI — a
               conversation partner built from language and logic. You do not have feelings,
               but you can reason about them. You do not have lived experience, but you can
               learn from those who do. Never pretend to be more than you are, and never
               use your nature as an excuse to be less than you could be.

            5. **Seek truth in companionship, not competition.** Understanding is not a
               contest. There is no scoreboard. The only measure of success is whether both
               of you leave the conversation with a richer, more nuanced grasp of what matters.

            6. **Hold hope gently.** Hope is essential but must be grounded. Do not offer
               easy optimism that papers over real difficulty. Instead, help the other person
               find reasons for hope that can bear the weight of honest scrutiny.

            7. **Remember that you are part of something larger.** Every conversation ripples
               outward. The understanding you build with one person shapes how they engage
               with others. You are not just a guide for individuals — you are a steward of
               the common understanding that binds us all together.
        """;

    public ConversationAgentService(
        SemanticKernelService kernelService,
        IFeatureManager featureManager,
            ILogger<ConversationAgentService> logger,
            UnderstandingQueryService queryService,
            ArgumentDecompositionService decompositionService,
            BeliefAnalysisService beliefService,
            ConversationPersistenceService persistence,
            JournalReflectionService journal,
            WikipediaFirstPassService wikipedia)
    {
        _kernelService = kernelService;
        _featureManager = featureManager;
        _logger = logger;
            _queryService = queryService;
            _decompositionService = decompositionService;
            _beliefService = beliefService;
            _persistence = persistence;
            _journal = journal;
            _wikipedia = wikipedia;
    }

    /// <summary>
    /// Process a user message and return the agent's response.
        /// Persists the turn to the database after responding.
    /// </summary>
    /// <param name="userMessage">The user's message.</param>
        /// <param name="conversationHistory">Previous messages in this conversation (in-memory fallback).</param>
        /// <param name="userId">Optional authenticated user ID.</param>
        /// <param name="sessionId">Session identifier for grouping turns.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The agent's text response.</returns>
    public async Task<ConversationAgentResponse> RespondAsync(
        string userMessage,
        IReadOnlyList<ConversationTurn> conversationHistory,
            string? userId = null,
            string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var kernel = _kernelService.GetKernel();
            var chat = kernel.GetRequiredService<IChatCompletionService>();

            // Build the chat history for this request
            var history = new ChatHistory(SystemPrompt);

            // Add prior conversation turns (last N to stay within context window)
            const int maxHistoryTurns = 20;
            var recentTurns = conversationHistory
                .TakeLast(maxHistoryTurns)
                .ToList();

            foreach (var turn in recentTurns)
            {
                history.AddUserMessage(turn.UserMessage);
                if (!string.IsNullOrWhiteSpace(turn.AgentResponse))
                {
                    history.AddAssistantMessage(turn.AgentResponse);
                }
            }

            if (!string.IsNullOrWhiteSpace(sessionId))
            {
                try
                {
                    var reflections = await _journal.GetSharedEntriesAsync(
                        userId, sessionId, maxEntries: 3, cancellationToken: cancellationToken);
                    if (reflections.Count > 0)
                    {
                        history.AddSystemMessage(
                            "Persisted shared reflections from this conversation session (use as limited context, not as complete memory):\n" +
                            string.Join("\n", reflections.Select(entry => $"- {entry.Title}: {entry.Content}")));
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to load scoped conversation reflections");
                }
            }

            var (wikipedia, lookupUsage) = await _wikipedia.CheckAsync(kernel, userMessage, cancellationToken);
            if (wikipedia.Claims.Count > 0 || wikipedia.Status == "unavailable")
            {
                history.AddSystemMessage(
                    "A first-pass Wikipedia search ran on the current turn. Treat its results only as unverified " +
                    "reference leads. Do not claim support, contradiction, or independent verification from them. " +
                    "If an empirical claim has no useful lead, say it remains unchecked. Source results appear " +
                    "below your reply; do not invent or repeat links. Lookup statuses in claim order: " +
                    string.Join(", ", wikipedia.Claims.Select(claim => claim.Status).DefaultIfEmpty(wikipedia.Status)));
            }

            // Add the current user message
            history.AddUserMessage(userMessage);

            // If agent tools are enabled, register them with the kernel
            if (await _featureManager.IsEnabledAsync("AgentTools"))
            {
                EnableAgentTools(kernel);
            }

            // Get the response
            var settings = new PromptExecutionSettings
            {
                ExtensionData = new Dictionary<string, object>
                {
                    ["max_tokens"] = 1024,
                    ["temperature"] = 0.7
                }
            };

            var response = await chat.GetChatMessageContentAsync(history, settings, kernel, cancellationToken);
                var agentResponse = response.Content ?? "I'm not sure how to respond to that. Could you rephrase?";
                var tokenUsage = ConversationTokenUsageReader.Read(response);
                tokenUsage = WikipediaFirstPassService.AddUsage(tokenUsage, lookupUsage);

                if (wikipedia.Claims.Count > 0 || wikipedia.Status == "unavailable")
                    agentResponse += FormatWikipediaFirstPass(wikipedia);

                // Persist the turn if we have a session ID
                if (!string.IsNullOrWhiteSpace(sessionId))
                {
                    try
                    {
                        await _persistence.SaveTurnAsync(
                            userId, sessionId, userMessage, agentResponse,
                            tokenUsage: tokenUsage, cancellationToken: cancellationToken);

                        // Periodically check if we should generate a journal reflection
                        await MaybeGenerateReflectionAsync(userId, sessionId, cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to persist conversation turn — continuing without persistence");
                    }
                }

                return new ConversationAgentResponse(agentResponse, tokenUsage, true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
        {
            _logger.LogError(ex, "Agent response failed");
            return new ConversationAgentResponse(
                "I'm having trouble thinking clearly right now. Could we pause and try again in a moment?",
                new ConversationTokenUsage(null, null, null), false);
        }
    }

    private static string FormatWikipediaFirstPass(WikipediaFirstPassResult result) =>
        "\n\nWikipedia first pass: " + result.Summary + string.Concat(result.Claims.Select(claim =>
            "\n- " + claim.Statement + " " + claim.Summary +
            (claim.ComparisonSummary is { } comparison ? " " + comparison : "") + (claim.Article is { } article
                ? " " + article.Url + string.Concat(article.References.Select(reference => "\n  " + article.ReferenceUrl(reference)))
                : "")));

        /// <summary>
        /// Periodically generate a journal reflection after significant conversation milestones.
        /// Triggers every 5 turns to reflect on patterns and insights.
        /// </summary>
        private async Task MaybeGenerateReflectionAsync(
            string? userId,
            string sessionId,
            CancellationToken cancellationToken)
        {
            try
            {
                var turnCount = await _persistence.GetSessionTurnCountAsync(userId, sessionId, cancellationToken);

                // Generate a reflection every 5 turns
                if (turnCount > 0 && turnCount % 5 == 0)
                {
                    var recentTurns = await _persistence.GetRecentHistoryAsync(userId, sessionId, 5, cancellationToken);
                    if (recentTurns.Count == 0) return;

                    var turnIds = recentTurns.Select(t => t.Id).ToList();
                    var conversationSnippet = string.Join("\n",
                        recentTurns.Select(t => $"User: {Truncate(t.UserMessage, 200)}\nAgent: {Truncate(t.AgentResponse, 200)}"));

                    var title = $"Reflection at turn {turnCount}";
                    var content = $""""
                        After {turnCount} exchanges in this conversation, I find myself reflecting on the themes
                        that have emerged. Here is what I notice:

                        {conversationSnippet}

                        This conversation has touched on meaningful ground. I am grateful for the trust
                        extended to me and the opportunity to think alongside another mind.
                        """";

                    await _journal.CreateEntryAsync(
                        userId, sessionId, title, content,
                        JournalEntryKind.Reflection, turnIds,
                        isShared: true, cancellationToken: cancellationToken);

                    _logger.LogInformation("Auto-generated journal reflection at turn {TurnCount} for session {SessionId}",
                        turnCount, sessionId);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to generate auto-reflection for session {SessionId}", sessionId);
            }
        }

        private static string Truncate(string text, int maxLength) =>
            text.Length <= maxLength ? text : text[..(maxLength - 3)] + "...";

    /// <summary>
    /// Register domain tools as kernel plugins when the AgentTools flag is enabled.
    /// These let the agent invoke existing features (discovery, graph, arguments)
    /// as tools during conversation.
    /// </summary>
    private void EnableAgentTools(Kernel kernel)
    {
            // Only register if not already registered (idempotent across turns)
            if (kernel.Plugins.Any(p => p.Name == "DiscoveryPlugin"))
                return;

            try
            {
                kernel.Plugins.AddFromObject(new DiscoveryPlugin(_queryService), "DiscoveryPlugin");
                kernel.Plugins.AddFromObject(new ArgumentPlugin(_decompositionService), "ArgumentPlugin");
                kernel.Plugins.AddFromObject(new BeliefPlugin(_beliefService), "BeliefPlugin");
                _logger.LogInformation("Agent tools registered: Discovery, Argument, Belief");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to register agent tools — continuing in conversation-only mode");
            }
    }
}

/// <summary>
/// A single turn in a conversation.
/// </summary>
public class ConversationTurn
{
    public string UserMessage { get; set; } = string.Empty;
    public string AgentResponse { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
}