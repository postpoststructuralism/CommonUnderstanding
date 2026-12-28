using CommonUnderstanding.Models;
using Microsoft.SemanticKernel;
using OpenAI.Chat;

namespace CommonUnderstanding.Services;

public static class ConversationTokenUsageReader
{
    public static ConversationTokenUsage Read(Microsoft.SemanticKernel.ChatMessageContent response)
    {
        var usage = (response.InnerContent as ChatCompletion)?.Usage;
        if (usage == null && response.Metadata?.TryGetValue("Usage", out var value) == true)
            usage = value as ChatTokenUsage;

        if (usage != null)
            return new ConversationTokenUsage(usage.InputTokenCount, usage.OutputTokenCount, usage.TotalTokenCount);

        var input = Count(response.Metadata, "PromptTokenCount");
        var output = Count(response.Metadata, "CandidatesTokenCount");
        var total = Count(response.Metadata, "TotalTokenCount");
        return new ConversationTokenUsage(input, output, total ?? (input + output));
    }

    private static long? Count(IReadOnlyDictionary<string, object?>? metadata, string key)
    {
        if (metadata == null || !metadata.TryGetValue(key, out var value)) return null;
        return value switch
        {
            int count when count >= 0 => count,
            long count when count >= 0 => count,
            _ => null
        };
    }
}
