using System.Text.Json;
using CommonUnderstanding.Models.CommunityAction;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace CommonUnderstanding.Services;

public sealed class TransitionAdviser(SemanticKernelService kernels, AiUsagePolicyService policy,
    ILogger<TransitionAdviser> logger)
{
    public async Task<TransitionAdvice?> SuggestAsync(TransitionIntake intake, CancellationToken ct)
    {
        await policy.EnforceAndTrackAsync(ct);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(40));
        try
        {
            var chat = kernels.GetKernel().GetRequiredService<IChatCompletionService>();
            var history = new ChatHistory("""
                You are A Common Understanding's work transition adviser. Be practical and respectful.
                Offer options; let the person decide. Prioritize paid work if income is urgent.
                Only suggest co-ops or time exchanges if requested; distinguish them from paid work.
                You only know the selected categories below, not the person's experience or location.
                Never guess eligibility, invent vacancies, companies or links, or claim to take actions.
                Return only JSON: {"nextSteps":["..."],"searchTerms":["..."]}.
                Give 2-3 concrete next steps the person can take and 1-3 short editable job-title or employer search terms.
                """);
            history.AddSystemMessage($"Situation: {intake.Situation}; urgency: {intake.Urgency}; " +
                $"remote: {intake.Remote}; cooperatives: {intake.OpenToCooperatives}; time banking: {intake.OpenToTimeBanking}.");
            history.AddUserMessage("Suggest work transition steps and search terms using the selected categories.");
            var settings = new PromptExecutionSettings
            {
                ExtensionData = new Dictionary<string, object> { ["max_tokens"] = 600, ["temperature"] = 0.3 }
            };
            var response = await chat.GetChatMessageContentAsync(history, settings, cancellationToken: deadline.Token);
            var advice = Parse(response.Content);
            if (advice is null)
                logger.LogWarning("Transition adviser returned an invalid response.");
            return advice;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is InvalidOperationException or OperationCanceledException or JsonException)
        {
            logger.LogWarning("Transition adviser unavailable ({ErrorType}).", ex.GetType().Name);
            return null;
        }
    }

    private static TransitionAdvice? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 4_000)
            return null;
        text = text.Trim();
        var firstLineEnd = text.IndexOf('\n');
        if (firstLineEnd >= 0 && text[..firstLineEnd].TrimEnd().Equals("```json", StringComparison.OrdinalIgnoreCase) &&
            text.EndsWith("```", StringComparison.Ordinal))
            text = text[(firstLineEnd + 1)..^3].Trim();

        using var json = JsonDocument.Parse(text);
        var root = json.RootElement;
        var steps = ReadItems(root, "nextSteps", 2, 320);
        var terms = ReadItems(root, "searchTerms", 1, 60);
        return steps is not null && terms is not null ? new(steps, terms) : null;
    }

    private static List<string>? ReadItems(JsonElement root, string name, int minimum, int maxLength)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var array) ||
            array.ValueKind != JsonValueKind.Array || array.GetArrayLength() < minimum || array.GetArrayLength() > 3)
            return null;
        var values = new List<string>();
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString()?.Trim() is not { Length: > 0 } value ||
                value.Length > maxLength || value.Any(char.IsControl))
                return null;
            values.Add(value);
        }
        return values;
    }
}
