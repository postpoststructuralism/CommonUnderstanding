using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CommonUnderstanding.Controllers;
using CommonUnderstanding.Data;
using CommonUnderstanding.Services.News;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CommonUnderstanding.Tests.Controllers;

public class BriefingIntegrationTests
{
    [Fact]
    public async Task DefaultBriefingSeparatesReviewedClaimsFromIndexedLinksAndPrivateUserChoices()
    {
        var folder = Directory.CreateTempSubdirectory();
        var fixturePath = Path.Combine(folder.FullName, "edition.json");
        var productionSnapshot = Environment.GetEnvironmentVariable("CU_REAL_WORLD_EVENTS_SNAPSHOT");
        var path = !string.IsNullOrWhiteSpace(productionSnapshot) && File.Exists(productionSnapshot)
            ? productionSnapshot : fixturePath;
        var webRoot = folder.CreateSubdirectory("wwwroot");
        var dbName = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        var source = new WorldEventSource("Transport Office", "Bus proposal", new Uri("https://example.org/news"),
            "Transport Office", new Uri("https://example.org/terms"));
        var story = new WorldEventCard("Bus proposal", [source], "Will demand change?", "The council proposed an extra route.",
            Propositions: [new("The council proposed a route.", "Claim", 1)], Id: "report-1", PublishedAt: now);
        var link = new WorldEventCard("Cuba travel", [source with { Outlet = "Example Press" }], null, null,
            Id: "indexed-2", Mode: "indexed", IndexedAt: now);
        WorldEventCard Indexed(string id, string path, string title) => link with
        {
            Id = id, Title = title, Sources = [source with { Outlet = "Another Press", Url = new Uri($"https://another.example/{path}") }]
        };
        var reaction = Indexed("indexed-3", "reacciones-tras-el-ataque-contra-cuba", "Reacciones tras el ataque contra Cuba");
        var storm = Indexed("indexed-4", "storm-forces-evacuations-in-luzon", "Storm forces evacuations in Luzon");
        EditorialReference Reference(WorldEventCard card) => new(card.StoryId,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(card.Sources[0].Url.OriginalString))));
        var review = new EditorialReview(now, [new("Related coverage in Cuba", [Reference(link), Reference(reaction)]),
            new("Storm evacuations in Luzon", [Reference(storm)])]);
        if (path == fixturePath)
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new WorldEventsEdition(now, [story, link, reaction, storm], EditorialReview: review)));
        try
        {
            using var host = await new HostBuilder().ConfigureWebHost(web =>
            {
                web.UseTestServer().UseWebRoot(webRoot.FullName);
                web.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["WorldEvents:Enabled"] = "true", ["WorldEvents:BriefingDefault"] = "true",
                    ["WorldEvents:SnapshotPath"] = path
                }));
                web.ConfigureServices(services =>
                {
                    services.AddSingleton(new DatabaseProviderInfo(false));
                    services.AddDbContextFactory<ApplicationDbContext>(options => options.UseInMemoryDatabase(dbName));
                    services.AddScoped<BriefingPreferenceStore>();
                    services.AddScoped<PersonalEventMap>();
                    services.AddSingleton<WorldEventsSnapshot>();
                    services.AddAuthentication("Test").AddCookie("Test");
                    services.AddAuthorization();
                    services.AddControllersWithViews().AddApplicationPart(typeof(WorldEventsController).Assembly);
                });
                web.Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.Use(async (context, next) =>
                    {
                        if (context.Request.Headers.TryGetValue("Test-Account", out var owner))
                            context.User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, owner.ToString())], "Test"));
                        await next();
                    });
                    app.UseAuthorization();
                    app.UseEndpoints(routes => routes.MapControllers());
                });
            }).StartAsync();
            using var client = host.GetTestClient();
            const string route = "/world-events/briefing";
            Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(route)).StatusCode);
            client.DefaultRequestHeaders.Add("Test-Account", "reader-a");
            Assert.EndsWith("/world-events/briefing", (await client.GetAsync("/world-events")).Headers.Location!.ToString());
            var response = await client.GetAsync(route);
            response.EnsureSuccessStatusCode();
            var html = await response.Content.ReadAsStringAsync();
            if (Environment.GetEnvironmentVariable("CU_BRIEFING_HTML_CAPTURE") is { Length: > 0 } capture)
                await File.WriteAllTextAsync(capture, html);
            if (path != fixturePath)
            {
                Assert.Contains("indexed links across", html);
                Assert.DoesNotContain("Topic clusters from indexed article URLs", html);
                using var snapshot = JsonDocument.Parse(await File.ReadAllTextAsync(path));
                if (snapshot.RootElement.TryGetProperty("editorialReview", out var liveReview))
                {
                    Assert.Contains("Editorial highlights", html);
                    foreach (var highlight in liveReview.GetProperty("highlights").EnumerateArray())
                        Assert.Contains(WebUtility.HtmlEncode(highlight.GetProperty("label").GetString()!), html);
                }
                var globalStory = snapshot.RootElement.GetProperty("events").EnumerateArray().First(card =>
                    card.GetProperty("sources")[0].GetProperty("outlet").GetString() == "Global News - World");
                var sourcePage = await client.GetStringAsync($"/world-events/story/{globalStory.GetProperty("id").GetString()}");
                Assert.Contains("Source: Global News", sourcePage);
                Assert.Contains("indexed links across", html);
                Assert.Contains("Today’s news at a glance", html);
                Assert.DoesNotContain("No current event synthesis has been independently reviewed", html);
                Assert.DoesNotContain("World Events · Preview", html);
                return;
            }
            Assert.Contains("The council proposed an extra route.", html);
            Assert.Contains("Found by GDELT; headline unavailable in the index", html);
            Assert.Single(Regex.Matches(html, "Related coverage in Cuba"));
            Assert.Contains("Storm evacuations in Luzon", html);
            Assert.Contains("not independent verification", html);
            Assert.DoesNotContain("Topic clusters from indexed article URLs", html);
            Assert.Contains("data-bq-form", html);
            Assert.Contains("/world-events/articles", html);
            Assert.Contains("Bus proposal", await client.GetStringAsync("/world-events/articles?q=Bus"));
            Assert.Contains("Bus proposal", await client.GetStringAsync("/world-events?q=Bus"));
            var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
            Assert.NotEmpty(token);
            var cookie = response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
            client.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", cookie);
            var save = await client.PostAsync(route + "/preferences", new FormUrlEncodedContent(new Dictionary<string, string>
                { ["__RequestVerificationToken"] = token, ["interests"] = "Cuba" }));
            Assert.Equal(HttpStatusCode.Redirect, save.StatusCode);
            Assert.Contains("You follow: Cuba", await client.GetStringAsync(route));
            var forged = await client.PostAsync(route + "/preferences", new FormUrlEncodedContent(new Dictionary<string, string>()));
            Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
            var position = await client.PostAsync("/world-events/story/report-1/save", new FormUrlEncodedContent(new Dictionary<string, string>
                { ["__RequestVerificationToken"] = token, ["revision"] = PersonalEventMap.Revision(story), ["number"] = "1",
                    ["stance"] = "unknown", ["reflection"] = "I would like one more source." }));
            Assert.Equal(HttpStatusCode.Redirect, position.StatusCode);
            Assert.Contains("I would like one more source", await client.GetStringAsync("/world-events/mine"));
            client.DefaultRequestHeaders.Remove("Test-Account");
            client.DefaultRequestHeaders.Add("Test-Account", "reader-b");
            Assert.DoesNotContain("You follow: Cuba", await client.GetStringAsync(route));
        }
        finally { folder.Delete(true); }
    }

}
