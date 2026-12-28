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
    public async Task MonitorIsOwnerOnlyAndReportsMissingProgress()
    {
        Assert.IsType<NotFoundResult>(await Create(true, "different-account", null).Monitor(default));
        var owner = Create(true, "owner", null);
        Assert.IsType<ViewResult>(await owner.Monitor(default));
        Assert.Equal(503, owner.Response.StatusCode);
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

    private static WorldEventsController Create(bool enabled, string? accountId, string? snapshotPath)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WorldEvents:Enabled"] = enabled.ToString(),
            ["WorldEvents:OwnerAccountId"] = "owner",
            ["WorldEvents:SnapshotPath"] = snapshotPath
        }).Build();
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
