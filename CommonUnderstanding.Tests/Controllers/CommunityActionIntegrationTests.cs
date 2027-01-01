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
                services.AddScoped<NodePlanningService>();
                services.AddScoped<EconomicNodeNetworkService>();
                services.AddScoped<NodeExchangeService>();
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
                app.UseEndpoints(routes => routes.MapControllerRoute("default", "{controller=Conversation}/{action=Index}/{id?}"));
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

    [Fact]
    public async Task PlanningWorkspaceRestrictsWritesAndStopsShowingWithdrawnEvidence()
    {
        using var host = await StartHostAsync();
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var evidence = new CommonUnderstanding.Models.Social.SocialArgument
        {
            Title = "Public repair study", WarrantText = "Observed demand", UserId = "author", IsPublic = true
        };
        db.SocialArguments.Add(evidence);
        db.UserAccounts.Add(new() { Id = "reader", Username = "reader" });
        await db.SaveChangesAsync();

        using var steward = host.GetTestClient();
        using var reader = host.GetTestClient();
        using var outsider = host.GetTestClient();
        const string planning = "/community-action/planning";
        Assert.Equal(HttpStatusCode.Redirect, (await outsider.GetAsync(planning)).StatusCode);
        steward.DefaultRequestHeaders.Add("Test-Account", "steward");
        reader.DefaultRequestHeaders.Add("Test-Account", "reader");
        outsider.DefaultRequestHeaders.Add("Test-Account", "outsider");

        var (_, createToken) = await ReadFormAsync(steward, planning + "/new");
        using var created = await SendAsync(steward, planning + "/new", createToken,
            ("Name", "Synthetic repair node"), ("ReaderUsername", "reader"));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var draft = Assert.IsType<Uri>(created.Headers.Location).ToString();
        var workspace = draft + "/work";
        Assert.Contains("Synthetic repair node", await reader.GetStringAsync(planning));
        Assert.DoesNotContain("Synthetic repair node", await outsider.GetStringAsync(planning));
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(workspace)).StatusCode);

        var (firstPlan, workToken) = await ReadFormAsync(steward, workspace);
        Assert.Contains("What needs doing?", firstPlan);
        Assert.DoesNotContain("name=\"Input.DependsOnId\"", firstPlan);
        using var quickAdd = await SendAsync(steward, workspace, workToken, ("Input.Objective", "Pick up spare tires"));
        Assert.Equal(HttpStatusCode.Redirect, quickAdd.StatusCode);
        var quickPlan = await reader.GetStringAsync(workspace);
        Assert.Contains("Pick up spare tires", quickPlan);
        Assert.DoesNotContain("Finish by:", quickPlan);
        var (_, readerToken) = await ReadFormAsync(reader, planning + "/new");
        using var blocked = await SendAsync(reader, workspace, readerToken);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);

        (string, string)[] fields = [("Input.Objective", "Run a repair session"), ("Input.SuccessMeasure", "Complete three repairs"),
            ("Input.StartsOn", "2027-01-04"), ("Input.EndsOn", "2027-01-05"), ("Input.Assumption", "Residents need repairs"),
            ("Input.PublicEvidenceLink", $"https://common-understanding-v2.azurewebsites.net/SocialView/Detail/{evidence.Id}")];
        using var badDependency = await SendAsync(steward, workspace, workToken,
            [.. fields, ("Input.DependsOnId", Guid.NewGuid().ToString())]);
        Assert.Contains("Choose a dependency from this workspace", await badDependency.Content.ReadAsStringAsync());
        using var added = await SendAsync(steward, workspace, workToken, fields);
        Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        var html = await reader.GetStringAsync(workspace);
        Assert.Contains("Complete three repairs", html);
        Assert.Contains($"href=\"/SocialView/Detail/{evidence.Id}\">Public repair study", html, StringComparison.OrdinalIgnoreCase);

        evidence.IsPublic = false;
        await db.SaveChangesAsync();
        html = await reader.GetStringAsync(workspace);
        Assert.Contains("linked public evidence is no longer available", html);
        Assert.DoesNotContain("Public repair study", html);
        Assert.DoesNotContain(evidence.Id.ToString(), html);
        using var rejected = await SendAsync(steward, workspace, workToken, fields);
        Assert.Contains("not available as public evidence", await rejected.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task EconomicNodeDraftCanStartWithOnlyANameAndBeResumedPrivately()
    {
        using var host = await StartHostAsync();
        using var owner = host.GetTestClient();
        using var outsider = host.GetTestClient();
        owner.DefaultRequestHeaders.Add("Test-Account", "owner");
        outsider.DefaultRequestHeaders.Add("Test-Account", "outsider");
        const string root = "/community-action/planning";
        var (_, token) = await ReadFormAsync(owner, root + "/new");
        using var created = await SendAsync(owner, root + "/new", token, ("Name", "Neighbourhood Bakery"));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var draft = Assert.IsType<Uri>(created.Headers.Location).ToString();
        var (initial, editToken) = await ReadFormAsync(owner, draft);
        Assert.Contains("Private draft", initial);
        Assert.Contains($"href=\"{draft}/work\">Open work plan", initial);
        Assert.DoesNotContain("What needs doing?", initial);
        using var saved = await SendAsync(owner, draft, editToken, ("Profile.Name", "Neighbourhood Bakery"),
            ("Profile.AreaServed", "West End"), ("Profile.Themes", "Local food"), ("Profile.Needs", "Grain supplier"),
            ("Profile.Contributions", "Surplus bread"));
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains($"href=\"{draft}\">Neighbourhood Bakery", await owner.GetStringAsync(root));
        var resumed = await owner.GetStringAsync(draft);
        foreach (var value in new[] { "West End", "Local food", "Grain supplier", "Surplus bread" })
            Assert.Contains(value, resumed);
        Assert.DoesNotContain("Neighbourhood Bakery", await outsider.GetStringAsync(root));
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(draft)).StatusCode);
        var (_, outsiderToken) = await ReadFormAsync(outsider, root + "/new");
        using var rejected = await SendAsync(outsider, draft, outsiderToken, ("Profile.Name", "Overwritten"));
        Assert.Equal(HttpStatusCode.NotFound, rejected.StatusCode);
    }

    [Fact]
    public async Task DirectorySharesOnlyOptedInFieldsAndRequiresReceiverToAcceptFederation()
    {
        using var host = await StartHostAsync();
        using var sender = host.GetTestClient();
        using var recipient = host.GetTestClient();
        const string root = "/community-action/planning";
        var directory = root + "/directory";
        Assert.Equal(HttpStatusCode.Redirect, (await sender.GetAsync(directory)).StatusCode);
        sender.DefaultRequestHeaders.Add("Test-Account", "sender");
        recipient.DefaultRequestHeaders.Add("Test-Account", "recipient");
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var bakery = new PlanningNode { Name = "Private bakery name", Needs = "Private grain budget", StewardId = "sender" };
        var federation = new PlanningNode { Name = "Regional federation", StewardId = "recipient" };
        db.CommunityActionPlanningNodes.AddRange(bakery, federation);
        await db.SaveChangesAsync();
        var bakeryPath = $"{root}/{bakery.Id}";
        var federationPath = $"{root}/{federation.Id}";

        var (_, senderToken) = await ReadFormAsync(sender, bakeryPath + "/connections");
        var (_, receiverToken) = await ReadFormAsync(recipient, federationPath + "/connections");
        var emptyDirectory = await recipient.GetStringAsync(directory);
        Assert.Contains("No nodes have been listed yet", emptyDirectory);
        Assert.DoesNotContain("Private bakery name", emptyDirectory);
        using var published = await SendAsync(sender, bakeryPath + "/publish", senderToken,
            ("name", "West End Bakery"), ("area", "West End"), ("themes", "Local food"));
        Assert.Equal(HttpStatusCode.Redirect, published.StatusCode);
        var ownMatch = await sender.GetStringAsync(directory + "?area=west&theme=food");
        Assert.Contains("West End Bakery", ownMatch);
        Assert.Contains("Your listing", ownMatch);
        Assert.DoesNotContain("Request a connection", ownMatch);
        using var listed = await SendAsync(recipient, federationPath + "/publish", receiverToken, ("name", federation.Name));
        Assert.Equal(HttpStatusCode.Redirect, listed.StatusCode);

        var matches = await recipient.GetStringAsync(directory + "?area=west&theme=food");
        Assert.Contains("West End Bakery", matches);
        Assert.DoesNotContain("Private grain budget", matches);
        var noMatch = await recipient.GetStringAsync(directory + "?theme=repair");
        Assert.DoesNotContain("West End Bakery", noMatch);
        Assert.Contains("No listed nodes match these filters", noMatch);
        Assert.Equal(HttpStatusCode.NotFound, (await recipient.GetAsync(bakeryPath)).StatusCode);
        using var requested = await SendAsync(sender, root + "/connections/request", senderToken,
            ("id", bakery.Id.ToString()), ("other", federation.Id.ToString()), ("kind", "Federation"));
        Assert.Equal(HttpStatusCode.Redirect, requested.StatusCode);
        Assert.Contains("Awaiting their approval", await sender.GetStringAsync(bakeryPath + "/connections"));
        using var selfAccept = await SendAsync(sender, federationPath + "/connections/accept", senderToken,
            ("other", bakery.Id.ToString()), ("kind", "Federation"));
        Assert.Equal(HttpStatusCode.NotFound, selfAccept.StatusCode);
        Assert.Contains("Incoming request", await recipient.GetStringAsync(federationPath + "/connections"));
        using var accepted = await SendAsync(recipient, federationPath + "/connections/accept", receiverToken,
            ("other", bakery.Id.ToString()), ("kind", "Federation"));
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.Contains("Join their federation · Connected", await sender.GetStringAsync(bakeryPath + "/connections"));
        Assert.Equal(HttpStatusCode.NotFound, (await recipient.GetAsync(bakeryPath + "/work")).StatusCode);

        using var unlisted = await SendAsync(sender, bakeryPath + "/unlist", senderToken);
        Assert.Equal(HttpStatusCode.Redirect, unlisted.StatusCode);
        Assert.DoesNotContain("West End Bakery", await recipient.GetStringAsync(directory));
        Assert.Contains("No connections or requests yet", await recipient.GetStringAsync(federationPath + "/connections"));
    }

    [Fact]
    public async Task SeededNetworkSupportsBrowsingDownAndBackUpWithoutMemberListings()
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Add("Test-Account", "browser");
        const string path = "/community-action/network";
        var nodes = EconomyCatalog.Nodes.ToDictionary(node => node.Slug);
        Assert.True(nodes.Count >= 150);
        foreach (var node in nodes.Values)
        {
            var seen = new HashSet<string> { node.Slug };
            for (var parent = node.ParentSlug; parent is not null; parent = nodes[parent].ParentSlug)
                Assert.True(seen.Add(parent), $"Cycle at {parent}");
        }

        Assert.Contains($"href=\"{path}/regional-network\"", await client.GetStringAsync(path));
        Assert.Contains($"href=\"{path}/bc\"", await client.GetStringAsync(path + "/regional-network"));
        Assert.Contains($"href=\"{path}/vancouver\"", await client.GetStringAsync(path + "/bc"));
        Assert.Contains($"href=\"{path}/vancouver-food\"", await client.GetStringAsync(path + "/vancouver"));
        var leaf = await client.GetStringAsync(path + "/vancouver-food");
        Assert.Contains("aria-label=\"Node hierarchy\"", leaf);
        Assert.Contains("Up to Vancouver", leaf);
        Assert.Contains("Planning example", leaf);
        Assert.Contains("What it needs", leaf);
        Assert.Contains("cold storage", leaf);
        Assert.Contains("18 loaves", leaf);
        Assert.Contains("not current vacancies or commitments", leaf);
        Assert.Contains($"href=\"{path}/vancouver-repair\"", leaf);
        var repair = await client.GetStringAsync(path + "/vancouver-repair");
        Assert.Contains("four need another session", repair);
        Assert.DoesNotContain("18 loaves", repair);
        Assert.DoesNotContain("Vancouver Food exchange", await client.GetStringAsync("/community-action/planning/directory"));
    }

    [Fact]
    public async Task GeographicNodesShowStandardServiceSlotsAndOnlyInheritExplicitSharing()
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Add("Test-Account", "browser");
        const string path = "/community-action/network/";
        var victoria = await client.GetStringAsync(path + "victoria");
        Assert.Contains("<strong>2</strong><span>Example decisions</span>", victoria);
        Assert.Contains("<strong>25</strong><span>Not assessed</span>", victoria);
        Assert.Contains("All 27 services", victoria);
        Assert.Contains("status=decisions", victoria);
        Assert.Contains("status=unassessed", victoria);
        Assert.DoesNotContain("Child care services", victoria);
        Assert.DoesNotContain("Food Production (6 roles)", victoria);
        var services = await client.GetStringAsync(path + "victoria?view=services");
        foreach (var service in new[] { "Fire &amp; emergency services", "Police", "Medical / paramedic services", "Construction",
                     "Water &amp; wastewater", "Child care services", "Municipal governance", "Library services" })
            Assert.Contains($"class=\"col-sm-4\">{service}", services);
        Assert.Contains("Shared through a node in this example", victoria);
        Assert.Contains($"href=\"{path}bc\">British Columbia", victoria);
        Assert.Contains("Areas in scope: Victoria, Kelowna, Prince George", victoria);
        var staffing = await client.GetStringAsync(path + "victoria?view=staffing");
        Assert.Contains("Food Production (6 roles)", staffing);
        Assert.Contains("Manufacturing (5 roles)", staffing);
        Assert.Contains("storage and distribution", staffing);
        var unassessed = await client.GetStringAsync(path + "victoria?view=services&status=unassessed");
        Assert.Contains("Child care services", unassessed);
        Assert.DoesNotContain("Areas in scope:", unassessed);
        Assert.Contains("Not practical for this node in this example", victoria);
        Assert.Contains("Not assessed", services);
        Assert.Contains("not operating services or emergency contacts", victoria);
        Assert.Contains("Shared through a node in this example", await client.GetStringAsync(path + "kelowna"));
        var vancouver = await client.GetStringAsync(path + "vancouver");
        Assert.Contains("Planned locally in this example", vancouver);
        Assert.Contains("Existing provider in this example", vancouver);
        Assert.DoesNotContain("Shared through a node", vancouver);
        Assert.DoesNotContain("Shared through a node", await client.GetStringAsync(path + "calgary"));
        Assert.DoesNotContain("<h2>Economic coverage</h2>", await client.GetStringAsync(path + "vancouver-food"));
    }

    [Fact]
    public async Task NetworkMapGroupsLocalActivitiesAndKeepsHierarchyAvailable()
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Add("Test-Account", "browser");
        const string path = "/community-action/network";
        var hierarchy = await client.GetStringAsync(path);
        Assert.Contains("view=map", hierarchy);
        Assert.DoesNotContain("leaflet@", hierarchy);
        Assert.Contains("Work and labour", hierarchy);
        Assert.Contains("Cooperative activities", hierarchy);
        Assert.Contains("Independent community", hierarchy);
        Assert.Contains("bi bi-geo-alt\" aria-hidden=\"true\"", hierarchy);
        Assert.Contains("Browse 4 local areas", hierarchy);
        Assert.Contains($"href=\"{path}/vancouver\">Vancouver", hierarchy);
        var map = await client.GetStringAsync(path + "?view=map&focus=vancouver-food");
        Assert.Contains("data-focus=\"vancouver-food\"", map);
        Assert.Contains("economic-node-map.js", map);
        Assert.DoesNotContain("economic-branch", map);
        Assert.Contains("mapped locations as text", map);
        Assert.Contains("data-node-slug=\"vancouver-food\"", map);
        Assert.DoesNotContain("data-node-slug=\"coop-network\"", map);
        Assert.Contains("focus=vancouver-food", await client.GetStringAsync(path + "/vancouver-food"));
        var places = NetworkGeography.GroupPlaces(EconomyCatalog.Nodes);
        Assert.True(places.Count >= 30);
        var vancouver = Assert.Single(places, place => place.Place.Slug == "vancouver");
        Assert.Contains(vancouver.Nodes, node => node.Slug == "vancouver-food");
        Assert.Contains(vancouver.Nodes, node => node.Slug == "vancouver-repair");
        Assert.All(EconomyCatalog.Nodes.Where(node => node.IsGeographic), node =>
            Assert.Contains(places, place => place.Nodes.Contains(node)));
    }

    [Fact]
    public async Task ConnectedNodesCompareApproveAndRecordDeliveryWithoutDoubleBooking()
    {
        using var host = await StartHostAsync();
        using var requester = host.GetTestClient();
        using var provider = host.GetTestClient();
        requester.DefaultRequestHeaders.Add("Test-Account", "requester");
        provider.DefaultRequestHeaders.Add("Test-Account", "provider");
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var a = new PlanningNode { Name = "Bakery", StewardId = "requester" };
        var b = new PlanningNode { Name = "Delivery cooperative", StewardId = "provider" };
        db.CommunityActionPlanningNodes.AddRange(a, b);
        db.CommunityActionNodeListings.AddRange(new EconomicNodeListing { NodeId = a.Id, Name = a.Name },
            new EconomicNodeListing { NodeId = b.Id, Name = b.Name });
        db.CommunityActionNodeConnections.Add(new() { FromId = a.Id, ToId = b.Id, Kind = EconomicConnectionKind.Geography, Accepted = true });
        await db.SaveChangesAsync();
        const string root = "/community-action/planning";
        var ap = $"{root}/{a.Id}/exchanges";
        var bp = $"{root}/{b.Id}/exchanges";
        var (_, token) = await ReadFormAsync(requester, ap);

        async Task<string> SendNeed(string need)
        {
            using var response = await SendAsync(requester, ap, token, ("provider", b.Id.ToString()), ("need", need),
                ("day", "2027-01-09"), ("hours", "10"));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            return Assert.IsType<Uri>(response.Headers.Location).ToString();
        }

        var first = await SendNeed("Deliver bread");
        var second = await SendNeed("Deliver produce");
        Assert.Equal(HttpStatusCode.NotFound, (await provider.GetAsync(first)).StatusCode);
        foreach (var path in new[] { first, second })
        {
            var providerPath = bp + "/" + path.Split('/')[^1];
            var (_, providerToken) = await ReadFormAsync(provider, providerPath);
            using var proposal = await SendAsync(provider, providerPath + "/proposal", providerToken,
                ("confirmed", "8"), ("first", "6"), ("second", "10"));
            Assert.Equal(HttpStatusCode.Redirect, proposal.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(provider, providerPath + "/approve", providerToken, ("hours", "6"))).StatusCode);
        }

        var comparison = await requester.GetStringAsync(first);
        Assert.Contains("4 hours of need remain", comparison);
        Assert.Contains("2 confirmed hours would remain available", comparison);
        Assert.Contains("Not enough confirmed hours remain for this option", comparison);
        Assert.DoesNotContain("Accept 10 hours", comparison);
        Assert.Equal(0, (await db.CommunityActionVolunteerCapacity.AsNoTracking().SingleAsync()).Allocated);
        Assert.Equal(HttpStatusCode.Redirect, (await SendAsync(requester, first + "/approve", token, ("hours", "10"))).StatusCode);
        Assert.Equal(0, (await db.CommunityActionVolunteerCapacity.AsNoTracking().SingleAsync()).Allocated);
        Assert.Equal(HttpStatusCode.Redirect, (await SendAsync(requester, first + "/approve", token, ("hours", "6"))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await SendAsync(requester, second + "/approve", token, ("hours", "6"))).StatusCode);
        Assert.Equal(6, (await db.CommunityActionVolunteerCapacity.AsNoTracking().SingleAsync()).Allocated);
        Assert.Contains("6 hours committed", await requester.GetStringAsync(first));
        Assert.DoesNotContain("Agreed contribution", await requester.GetStringAsync(second));
        Assert.Equal(HttpStatusCode.Redirect, (await SendAsync(requester, first + "/delivery", token, ("hours", "5"))).StatusCode);
        Assert.Contains("5 hours received", await requester.GetStringAsync(first));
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
