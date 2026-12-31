using System.Net;
using System.Text.RegularExpressions;
using System.Security.Claims;
using CommonUnderstanding.Controllers;
using CommonUnderstanding.Data;
using CommonUnderstanding.Models.CommunityAction;
using CommonUnderstanding.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CommonUnderstanding.Tests.Controllers;

public class CommunityActionIntegrationTests
{
    private static Task<IHost> StartHostAsync()
    {
        var database = Guid.NewGuid().ToString();
        return new HostBuilder().ConfigureWebHost(web =>
        {
            web.UseTestServer();
            web.ConfigureServices(services =>
            {
                services.AddSingleton(new DatabaseProviderInfo(false));
                services.AddDbContext<ApplicationDbContext>(options => options.UseInMemoryDatabase(database));
                services.AddScoped<CommunityActionService>();
                services.AddMemoryCache();
                services.AddHttpClient();
                services.AddSingleton(TimeProvider.System);
                services.AddScoped<TransitionJobBoardService>();
                services.AddScoped(sp => new TransitionAdviser(null!, null!, sp.GetRequiredService<ILogger<TransitionAdviser>>()));
                services.AddAuthentication("Test").AddCookie("Test");
                services.AddAuthorization();
                services.AddControllersWithViews().AddApplicationPart(typeof(CommunityActionController).Assembly);
            });
            web.Configure(app =>
            {
                app.UseRouting();
                app.UseAuthentication();
                app.Use(async (context, next) =>
                {
                    if (context.Request.Headers.TryGetValue("Test-Account", out var account))
                        context.User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, account.ToString())], "Test"));
                    await next();
                });
                app.UseAuthorization();
                app.UseEndpoints(routes => routes.MapControllers());
            });
        }).StartAsync();
    }

    [Fact]
    public async Task HubLinksToEachSectionAndOnlyPlanOwnerGetsResumeLink()
    {
        using var host = await StartHostAsync();

        using var scope = host.Services.CreateScope();
        var board = scope.ServiceProvider.GetRequiredService<CommunityActionService>();
        var id = await board.CreateAsync(new() { Title = "Help at the repair cafe", Description = "One hour on Saturday" }, "owner", default);
        await board.SaveIntakeAsync("owner", new() { Skills = "Private bicycle repair skills", Remote = true },
            WorkSituation.ChangingWork, WorkUrgency.Soon, default);

        using var client = host.GetTestClient();
        const string root = "/community-action";
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(root + "/requests")).StatusCode);
        client.DefaultRequestHeaders.Add("Test-Account", "owner");
        var hub = await client.GetStringAsync(root);
        foreach (var section in new[] { "requests", "transition", "economy" })
            Assert.Contains($"href=\"{root}/{section}\"", hub);
        Assert.DoesNotContain("Help at the repair cafe", hub);
        Assert.Contains("Help at the repair cafe", await client.GetStringAsync(root + "/requests"));
        var detail = await client.GetStringAsync($"{root}/{id}");
        Assert.Contains($"aria-current=\"true\" href=\"{root}/requests\"", detail);
        Assert.Contains("Back to the request board", detail);

        var transition = await client.GetStringAsync(root + "/transition");
        Assert.Contains($"href=\"{root}/transition/plan\">View my plan", transition);
        Assert.Contains($"href=\"{root}/transition/jobs\">Browse jobs", transition);
        using var planResponse = await client.GetAsync(root + "/transition/plan");
        planResponse.EnsureSuccessStatusCode();
        var plan = await planResponse.Content.ReadAsStringAsync();
        var planCookie = planResponse.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        Assert.Contains("Private bicycle repair skills", plan);
        Assert.Contains($"aria-current=\"true\" href=\"{root}/transition\"", plan);
        Assert.Contains("/transition/jobs?remoteOnly=True", plan);
        Assert.Contains("name=\"ReviewedProfile.Strengths\"", plan);
        Assert.Contains("data-work-interview", plan);
        Assert.Contains("work-transition-interview.js", plan);
        var token = Regex.Match(plan, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", planCookie);
        using var unconsented = await client.PostAsync(root + "/transition/advice", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["ReviewedProfile.Strengths"] = "Edited profile",
            ["ReviewedProfile.Needs"] = "Paid work", ["ReviewedProfile.Urgency"] = "Soon"
        }));
        var unconsentedHtml = await unconsented.Content.ReadAsStringAsync();
        unconsented.EnsureSuccessStatusCode();
        Assert.Contains("Review the profile and confirm", unconsentedHtml);
        Assert.Contains("Edited profile", unconsentedHtml);

        client.DefaultRequestHeaders.Remove("Test-Account");
        client.DefaultRequestHeaders.Add("Test-Account", "other");
        transition = await client.GetStringAsync(root + "/transition");
        Assert.Contains("href=\"#private-plan\">Make a private plan", transition);
        Assert.DoesNotContain("View my plan", transition);
        Assert.DoesNotContain("Private bicycle repair skills", transition);
        Assert.Equal(root + "/transition", (await client.GetAsync(root + "/transition/plan")).Headers.Location?.ToString());
    }

    [Theory]
    [InlineData("close", "Closed", 0)]
    [InlineData("delivered", "Help delivered", 1)]
    public async Task OfferLifecycleDistinguishesClosureFromDelivery(string finish, string status, int delivered)
    {
        using var host = await StartHostAsync();
        using var owner = host.GetTestClient();
        using var recipient = host.GetTestClient();
        const string root = "/community-action";
        Assert.Equal(HttpStatusCode.Redirect, (await recipient.GetAsync(root + "/offers")).StatusCode);
        owner.DefaultRequestHeaders.Add("Test-Account", "offer-owner");
        recipient.DefaultRequestHeaders.Add("Test-Account", "offer-recipient");

        var (creation, form) = await ReadFormAsync(owner, root + "/offers/new");
        Assert.Contains("Post offer for signed-in members", creation);
        using var posted = await SendAsync(owner, root + "/offers/new", form,
            ("Title", "Repair a bicycle tire"), ("Description", "One non-monetary repair"));
        Assert.Equal(HttpStatusCode.Redirect, posted.StatusCode);
        var detail = Assert.IsType<Uri>(posted.Headers.Location).ToString();
        Assert.Contains("Repair a bicycle tire", await recipient.GetStringAsync(root + "/offers"));
        Assert.DoesNotContain("Repair a bicycle tire", await recipient.GetStringAsync(root + "/requests"));

        var (open, recipientForm) = await ReadFormAsync(recipient, detail);
        Assert.Contains("Ask for this help", open);
        using var offered = await SendAsync(recipient, detail + "/respond", recipientForm);
        Assert.Equal(HttpStatusCode.Redirect, offered.StatusCode);
        Assert.Contains("You asked for this help", await recipient.GetStringAsync(detail));

        var (responses, ownerForm) = await ReadFormAsync(owner, detail);
        Assert.Contains("name=\"responderId\" value=\"offer-recipient\"", responses);
        Assert.DoesNotContain("Mark help delivered and close", responses);
        using var accepted = await SendAsync(owner, detail + "/accept", ownerForm, ("responderId", "offer-recipient"));
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        var (acceptedDetails, closeForm) = await ReadFormAsync(owner, detail);
        Assert.Contains("<strong>Status:</strong> Accepted", acceptedDetails);
        Assert.Contains("Mark help delivered and close", acceptedDetails);
        using var finished = await SendAsync(owner, detail + "/" + finish, closeForm);
        Assert.Equal(HttpStatusCode.Redirect, finished.StatusCode);
        var closed = await recipient.GetStringAsync(detail);
        Assert.Contains($"<strong>Status:</strong> {status}", closed);
        Assert.DoesNotContain("Ask for this help", closed);
        var matching = await owner.GetStringAsync(root + "/economy/matching");
        Assert.Contains($"Posts marked help delivered by their owner</dt><dd>{delivered}</dd>", matching);
    }

    private static async Task<(string Html, string Token)> ReadFormAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        if (response.Headers.TryGetValues("Set-Cookie", out var cookies) &&
            cookies.SingleOrDefault(cookie => cookie.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal)) is { } antiforgery)
        {
            client.DefaultRequestHeaders.Remove("Cookie");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", antiforgery.Split(';')[0]);
        }
        var html = await response.Content.ReadAsStringAsync();
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token);
        return (html, token);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, string token,
        params (string Key, string Value)[] fields)
    {
        using var form = new FormUrlEncodedContent(fields.Append(("__RequestVerificationToken", token))
            .Select(field => new KeyValuePair<string, string>(field.Item1, field.Item2)));
        return await client.PostAsync(path, form);
    }
}
