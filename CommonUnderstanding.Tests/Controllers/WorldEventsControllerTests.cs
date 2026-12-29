using System.Security.Claims;
using CommonUnderstanding.Controllers;
using CommonUnderstanding.Services.News;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CommonUnderstanding.Tests.Controllers;

public sealed class WorldEventsControllerTests
{
    [Theory]
    [InlineData(false, "owner")]
    [InlineData(true, null)]
    public async Task DisabledOrMissingAccountCannotReadEdition(bool enabled, string? accountId)
    {
        var controller = Create(enabled, accountId, null);
        Assert.IsType<NotFoundResult>(await controller.Index(default));
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("different-account")]
    public async Task SignedInAccountsReachEditionWithoutOwnerRestriction(string accountId)
    {
        var controller = Create(true, accountId, null);
        var result = Assert.IsType<ViewResult>(await controller.Index(default));
        Assert.Null(result.Model);
        Assert.Equal(503, controller.Response.StatusCode);
    }

    [Fact]
    public async Task MainRouteDefaultsToBriefingAndPermanentArticlesRouteKeepsTheList()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "{\"generatedAt\":\"2026-12-28T12:00:00Z\",\"events\":[]}");
            var controller = Create(true, "reader", path, briefingDefault: null);
            var redirect = Assert.IsType<RedirectToActionResult>(await controller.Index(default));
            Assert.Equal("Briefing", redirect.ActionName);
            var direct = Assert.IsType<ViewResult>(await Create(true, "reader", path).Index(default));
            Assert.IsType<WorldEventsListing>(direct.Model);
            var articles = Assert.IsType<ViewResult>(await controller.Articles(default));
            Assert.Equal("Index", articles.ViewName);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task MonitorIsOwnerOnlyAndReportsMissingProgress()
    {
        Assert.IsType<NotFoundResult>(await Create(true, "different-account", null).Monitor(default));
        var owner = Create(true, "owner", null);
        Assert.IsType<ViewResult>(await owner.Monitor(default));
        Assert.Equal(503, owner.Response.StatusCode);
    }

    [Fact]
    public async Task EditionListsDatedStoriesNewestFirstRegardlessOfReviewStatus()
    {
        var temp = Path.GetTempFileName();
        try
        {
            var sources = new[] { new WorldEventSource("Publisher", "Headline", new Uri("https://example.org/story"),
                "Publisher", new Uri("https://example.org/terms")) };
            var newer = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
            var edition = new WorldEventsEdition(newer, [
                new("Reviewed", sources, null, null, PublishedAt: newer.AddDays(-2)),
                new("Undated", sources, null, null, Mode: "source"),
                new("Latest", sources, null, null, Mode: "source", PublishedAt: newer)]);
            await File.WriteAllTextAsync(temp, System.Text.Json.JsonSerializer.Serialize(edition));

            var view = Assert.IsType<ViewResult>(await Create(true, "different-account", temp).Index(default));
            Assert.Equal(new[] { "Latest", "Reviewed", "Undated" }, Assert.IsType<WorldEventsListing>(view.Model).Events.Select(story => story.Title));
        }
        finally { File.Delete(temp); }
    }

    [Fact]
    public async Task IndexedLinksAreSearchableWithoutBeingCountedAsRecentlyPublished()
    {
        var temp = Path.GetTempFileName();
        try
        {
            var now = DateTimeOffset.UtcNow;
            var source = new WorldEventSource("dw.com", "flights to cuba resume", new Uri("https://www.dw.com/flights-to-cuba-resume"),
                "Indexed by GDELT", new Uri("https://blog.gdeltproject.org/data-tools/"));
            var edition = new WorldEventsEdition(now, [new(source.Headline, [source], null, null,
                Id: "indexed-1", Mode: "indexed", IndexedAt: now.AddMinutes(-1))]);
            await File.WriteAllTextAsync(temp, System.Text.Json.JsonSerializer.Serialize(edition));
            var controller = Create(true, "owner", temp);
            var view = Assert.IsType<ViewResult>(await controller.Index(default, q: "Cuba"));
            var listing = Assert.IsType<WorldEventsListing>(view.Model);
            Assert.Equal((1, 1, 0), (listing.Matches, listing.Indexed, listing.Recent));
            Assert.Null(listing.LatestPublishedAt);
            Assert.IsType<NotFoundResult>(await controller.Story("indexed-1", default));
        }
        finally { File.Delete(temp); }
    }

    [Fact]
    public async Task ReturningToEditionReadsTheNewSnapshotEvenWhenStoryCountIsUnchanged()
    {
        var temp = Path.GetTempFileName();
        try
        {
            var controller = Create(true, "different-account", temp);
            const string edition = """
                {"generatedAt":"2026-12-26T12:00:00Z","events":[{"id":"report-4","title":"Earlier story","sources":[
                {"outlet":"Publisher","headline":"Earlier story","url":"https://example.org/story","credit":"Publisher","licenseUrl":"https://example.org/terms"}]}]}
                """;
            await File.WriteAllTextAsync(temp, edition);
            var first = Assert.IsType<WorldEventsListing>(Assert.IsType<ViewResult>(await controller.Index(default)).Model);
            await File.WriteAllTextAsync(temp, edition.Replace("Earlier story", "New story").Replace("12:00:00Z", "12:15:00Z"));
            var next = Assert.IsType<WorldEventsListing>(Assert.IsType<ViewResult>(await controller.Index(default)).Model);

            Assert.Equal("Earlier story", Assert.Single(first.Events).Title);
            Assert.Equal("New story", Assert.Single(next.Events).Title);
            Assert.Equal(TimeSpan.FromMinutes(15), next.GeneratedAt - first.GeneratedAt);
        }
        finally { File.Delete(temp); }
    }

    [Fact]
    public async Task LargeEditionSupportsPagingAndSearchAcrossTheEntireSnapshot()
    {
        var temp = Path.GetTempFileName();
        try
        {
            var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
            var stories = Enumerable.Range(1, 2000).Select(number => new WorldEventCard(
                $"Story {number}", [new(number == 2000 ? "Café News" : "Publisher", "Headline",
                    new Uri($"https://example.org/story/{number}"), "Publisher", new Uri("https://example.org/terms"))],
                null, null, Id: $"report-{number}", PublishedAt: now.AddMinutes(-number))).ToArray();
            await File.WriteAllTextAsync(temp, System.Text.Json.JsonSerializer.Serialize(new WorldEventsEdition(now, stories)));
            var controller = Create(true, "owner", temp);

            var second = Assert.IsType<WorldEventsListing>(Assert.IsType<ViewResult>(await controller.Index(default, p: 2)).Model);
            Assert.Equal((2000, 67, 1440, 30), (second.Total, second.Pages, second.Recent, second.Events.Count));
            Assert.Equal("report-31", second.Events[0].StoryId);
            var search = Assert.IsType<WorldEventsListing>(Assert.IsType<ViewResult>(await controller.Index(default, q: "cafe news")).Model);
            Assert.Equal("report-2000", Assert.Single(search.Events).StoryId);
            Assert.IsType<ViewResult>(await controller.Story("report-2000", default));

            await File.WriteAllTextAsync(temp, System.Text.Json.JsonSerializer.Serialize(new WorldEventsEdition(now, [.. stories, stories[0]])));
            controller = Create(true, "owner", temp);
            Assert.Null(Assert.IsType<ViewResult>(await controller.Index(default)).Model);
            Assert.Equal(503, controller.Response.StatusCode);
        }
        finally { File.Delete(temp); }
    }

    [Fact]
    public async Task StoryRouteSelectsTheRequestedCardById()
    {
        var temp = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(temp, """
                {"generatedAt":"2026-12-26T12:00:00Z","events":[{"id":"report-4","title":"A story","sources":[
                {"outlet":"Publisher","headline":"A story","url":"https://example.org/story","credit":"Publisher","licenseUrl":"https://example.org/terms"}]}]}
                """);
            var controller = Create(true, "different-account", temp);
            var view = Assert.IsType<ViewResult>(await controller.Story("report-4", default));
            Assert.Equal("A story", Assert.IsType<WorldEventCard>(view.Model).Title);
            Assert.IsType<NotFoundResult>(await controller.Story("report-5", default));
        }
        finally { File.Delete(temp); }
    }

    private static WorldEventsController Create(bool enabled, string? accountId, string? snapshotPath, bool? briefingDefault = false)
    {
        var values = new Dictionary<string, string?>
        {
            ["WorldEvents:Enabled"] = enabled.ToString(),
            ["WorldEvents:OwnerAccountId"] = "owner",
            ["WorldEvents:SnapshotPath"] = snapshotPath
        };
        if (briefingDefault is bool value) values["WorldEvents:BriefingDefault"] = value.ToString();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var identity = new ClaimsIdentity(accountId is null ? [] : [new Claim(ClaimTypes.NameIdentifier, accountId)], "test");
        var environment = new TestEnvironment();
        return new WorldEventsController(new WorldEventsSnapshot(configuration, environment,
            NullLogger<WorldEventsSnapshot>.Instance), configuration)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new(identity) } }
        };
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "world-events-test-webroot");
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public string ApplicationName { get; set; } = nameof(CommonUnderstanding);
        public string EnvironmentName { get; set; } = "Test";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
