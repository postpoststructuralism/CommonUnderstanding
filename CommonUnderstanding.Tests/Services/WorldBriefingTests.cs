using CommonUnderstanding.Services.News;
using Xunit;

namespace CommonUnderstanding.Tests.Services;

public sealed class WorldBriefingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly WorldEventSource Source = new("Outlet", "Cuba aviation update",
        new Uri("https://example.org/cuba"), "Wire", new Uri("https://example.org/license"));
    private static readonly WorldEventCard Story = new("Cuba update", [Source], null,
        "A transport plan was announced.", PublishedAt: Now);

    [Fact]
    public void DiscoveryAndMetadataNeverStandInForReviewedReporting()
    {
        var bare = Story with { ReviewedSummary = null };
        Assert.Empty(WorldBriefing.Build(new(Now, new[] {
            Story with { Mode = "indexed", IndexedAt = Now }, Story with { Mode = "source" },
            bare with { ReviewedQuestion = "What changed?" }, bare with { ReviewedAiSummary = Source.Headline },
            bare with { Propositions = [new("It may help.", "Assumption", 1)] },
            Story with { PublishedAt = null, IndexedAt = Now }, Story with { PublishedAt = Now.AddTicks(1) },
            Story with { PublishedAt = Now.AddDays(-1).AddTicks(-1), IndexedAt = Now }
        }.Select((story, i) => story with { Id = i.ToString() }).ToArray())));
    }

    [Fact]
    public void SelectsFiveDistinctNewestReportsWithinTheEditionWindow()
    {
        var reports = Enumerable.Range(0, 6).Select(i => Story with
            { Id = i.ToString(), PublishedAt = Now.AddHours(-i) }).Reverse().ToArray();
        var briefing = WorldBriefing.Build(new(Now, [.. reports, Story with { Id = "0" }]));
        Assert.Equal(new[] { "0", "1", "2", "3", "4" }, briefing.Select(item => item.Story.StoryId));
        var item = Assert.Single(WorldBriefing.Build(new(Now, [Story with { PublishedAt = Now.AddDays(-1) }])));
        Assert.Contains("Transport", item.Topics);
        Assert.DoesNotContain("Aviation", item.Topics);
        Assert.Contains("one report", item.Uncertainty);
    }

    [Fact]
    public void AttributesClaimAndTracesOnlyTheConclusionsOwnPremises()
    {
        var story = Story with { ReviewedSummary = null, Sources = [Source, Source with { Outlet = "Second" }],
            Propositions = [new("Other record", "Evidence", 1), new("Minutes", "Evidence", 2),
                new("Officials proposed a route.", "Claim", 2, [2]), new("Funding continues.", "Assumption", 2),
                new("The route could open.", "Conclusion", 2, [3, 4])] };
        var item = Assert.Single(WorldBriefing.Build(new(Now, [story])));
        Assert.Contains("Second", item.Summary);
        Assert.DoesNotContain("Outlet", item.Summary);
        Assert.Contains("Officials proposed", item.Summary);
        Assert.Contains("#2", item.Reasoning);
        Assert.DoesNotContain("#1", item.Reasoning);
        Assert.Contains("Funding continues", item.Reasoning);
    }

    [Fact]
    public void RejectsBrokenEvidenceReferences()
    {
        Assert.Empty(WorldBriefing.Build(new(Now, [
            Story with { Id = "a", Propositions = [new("Unsupported", "Claim", 2)] },
            Story with { Id = "b", Propositions = [new("Circular", "Conclusion", 1, [1])] }
        ])));
    }
}
