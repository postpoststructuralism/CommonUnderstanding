using CommonUnderstanding.Services.News;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace CommonUnderstanding.Tests.Services;

public sealed class BriefingPageTests
{
    [Fact]
    public void OnlyAgentSelectionsAreHighlightedAndTheirLinksMustStillBeInTheEdition()
    {
        var now = new DateTimeOffset(2026, 12, 29, 4, 0, 0, TimeSpan.Zero);
        var directSource = new WorldEventSource("Global News", "Cuba headline", new Uri("https://globalnews.ca/news/cuba"),
            "Global News", new Uri("https://globalnews.ca/terms"));
        WorldEventCard Link(string id, string domain, string title) => new(title,
            [new(domain, title, new Uri($"https://{domain}/{id}-{title.Replace(' ', '-') }"),
                "Indexed by GDELT", new Uri("https://blog.gdeltproject.org/data-tools/"))], null, null,
            Id: id, Mode: "indexed", IndexedAt: now.AddMinutes(-10));
        var edition = new WorldEventsEdition(now,
        [
            Link("1", "one.example", "Cuba attack reports"),
            Link("2", "two.example", "Cuba attack infrastructure"),
            Link("3", "three.example", "Cuba attack shipyard"),
            Link("4", "one.example", "Cuba US strike reaction"),
            Link("5", "four.example", "Ataque estados unidos Cuba"),
            Link("6", "five.example", "Estados unidos sanciona Cuba"),
            Link("7", "six.example", "Cuba Estados unidos ataque"),
            new WorldEventCard("Cuba headline", [directSource], null, null, Id: "source-1", Mode: "source", PublishedAt: now)
        ]);

        var preferences = new BriefingPreferences("Cuba", "");
        Assert.Empty(BriefingPage.Create(edition, preferences).Highlights);
        EditorialReference Reference(int index)
        {
            var story = edition.Events[index];
            return new(story.StoryId, Convert.ToHexStringLower(SHA256.HashData(
                Encoding.UTF8.GetBytes(story.Sources[0].Url.OriginalString))));
        }
        var review = new EditorialReview(now.AddMinutes(-1),
        [
            new("Reports on strikes in Cuba", [Reference(0), Reference(3), Reference(7)]),
            new("Duplicate selection", [Reference(0)]),
            new("Gone from this edition", [new("removed", Reference(1).UrlHash)]),
            new("Link changed since review", [new(Reference(2).StoryId, Reference(1).UrlHash)])
        ]);
        var briefing = BriefingPage.Create(edition with { EditorialReview = review }, preferences);

        Assert.Empty(briefing.Developments);
        Assert.Equal(7, briefing.RecentIndexed);
        Assert.Equal(6, briefing.CoverageDomains);
        Assert.True(briefing.InitialCoverageBaseline);
        var highlight = Assert.Single(briefing.Highlights);
        Assert.Equal("Reports on strikes in Cuba", highlight.Label);
        Assert.Equal(new[] { "1", "4", "source-1" }, highlight.Links.Select(link => link.Story.StoryId));
        Assert.Contains(briefing.Personal, match => match.Reason == "You follow: Cuba");
        Assert.Equal(1, briefing.RecentDirect);
        Assert.Empty(BriefingPage.Create(edition with { EditorialReview = review }, preferences, now.AddHours(4)).Highlights);
    }
}
