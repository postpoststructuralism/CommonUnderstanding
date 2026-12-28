using CommonUnderstanding.Models;
using CommonUnderstanding.Services;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace CommonUnderstanding.Tests.Services;

public sealed class ConversationTokenUsageReaderTests
{
    [Theory]
    [InlineData(10, 5, 15)]
    [InlineData(0, 0, 0)]
    public void ReadsProviderCountsIncludingZero(int input, int output, int total)
    {
        var response = new ChatMessageContent(AuthorRole.Assistant, "reply", metadata: new Dictionary<string, object?>
        {
            ["PromptTokenCount"] = input,
            ["CandidatesTokenCount"] = (long)output,
            ["TotalTokenCount"] = total
        });
        Assert.Equal(new ConversationTokenUsage(input, output, total), ConversationTokenUsageReader.Read(response));
    }

    [Fact]
    public void MissingOrInvalidCountsRemainUnknown()
    {
        var response = new ChatMessageContent(AuthorRole.Assistant, "reply", metadata: new Dictionary<string, object?>
        {
            ["PromptTokenCount"] = -1,
            ["CandidatesTokenCount"] = "5"
        });
        Assert.Equal(new ConversationTokenUsage(null, null, null), ConversationTokenUsageReader.Read(response));
    }

    [Fact]
    public void AddsInputAndOutputOnlyWhenBothAreKnown()
    {
        var metadata = new Dictionary<string, object?> { ["PromptTokenCount"] = 4, ["CandidatesTokenCount"] = 6 };
        Assert.Equal(10L, ConversationTokenUsageReader.Read(new ChatMessageContent(AuthorRole.Assistant, "reply", metadata: metadata)).TotalTokens);
        metadata.Remove("CandidatesTokenCount");
        Assert.Null(ConversationTokenUsageReader.Read(new ChatMessageContent(AuthorRole.Assistant, "reply", metadata: metadata)).TotalTokens);
    }
}
