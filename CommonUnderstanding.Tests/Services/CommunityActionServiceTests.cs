using CommonUnderstanding.Data;
using CommonUnderstanding.Controllers;
using CommonUnderstanding.Models.CommunityAction;
using CommonUnderstanding.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using static CommonUnderstanding.Services.CommunityActionService.ChangeResult;

namespace CommonUnderstanding.Tests.Services;

public class CommunityActionServiceTests
{
    [Fact]
    public void EconomyCatalogPreservesSourceScenariosAndEveryNodeParentResolves()
    {
        Assert.Equal(88, EconomyCatalog.Source.Professions.Count);
        Assert.Equal(5, EconomyCatalog.Source.Chains.Count);
        var cleanEnergy = Assert.Single(EconomyCatalog.Source.Chains, chain => chain.Code == "CleanEnergyEquipment");
        Assert.Equal(18_000, cleanEnergy.Segments.Values.Sum());
        var nodes = EconomyCatalog.Nodes.ToDictionary(node => node.Slug);
        foreach (var node in nodes.Values)
        {
            var seen = new HashSet<string> { node.Slug };
            var parent = node.ParentSlug;
            while (parent is not null)
            {
                Assert.True(seen.Add(parent), $"Cycle from {node.Slug}");
                Assert.True(nodes.TryGetValue(parent, out var parentNode), $"Missing parent {parent}");
                parent = parentNode!.ParentSlug;
            }
        }
    }

    [Fact]
    public async Task TransitionIntakeIsPrivateAndCanBeUpdated()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options, new DatabaseProviderInfo(false));
        var board = new CommunityActionService(db);
        var input = new TransitionIntakeInput { Skills = " Inventory ", OpenToCooperatives = true };
        await board.SaveIntakeAsync("owner", input, WorkSituation.LostJob, WorkUrgency.Immediate, default);

        Assert.Null(await board.ReadIntakeAsync("other", default));
        var saved = await board.ReadIntakeAsync("owner", default);
        Assert.Equal("Inventory", saved!.Skills);
        Assert.True(saved.ToInput().OpenToCooperatives);

        input.Skills = "Scheduling";
        await board.SaveIntakeAsync("owner", input, WorkSituation.ChangingWork, WorkUrgency.Exploring, default);
        var updated = Assert.Single(await db.CommunityActionIntakes.ToListAsync());
        Assert.Equal("Scheduling", updated.Skills);
        Assert.Equal(WorkSituation.ChangingWork, updated.Situation);
    }

    [Fact]
    public async Task TransitionAdviceDoesNotRunWithoutConsentOrWithoutTheCallersIntake()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options, new DatabaseProviderInfo(false));
        var board = new CommunityActionService(db);
        await board.SaveIntakeAsync("owner", new() { Skills = "Inventory" }, WorkSituation.LostJob, WorkUrgency.Immediate, default);

        var controller = new CommunityActionController(board, null!, null!)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        var context = controller.HttpContext;
        context.User = new(new ClaimsIdentity([new(ClaimTypes.NameIdentifier, "other")], "Test"));
        var redirect = Assert.IsType<RedirectToActionResult>(await controller.Advice(new() { Consent = true }, default));
        Assert.Equal(nameof(CommunityActionController.Transition), redirect.ActionName);

        context.User = new(new ClaimsIdentity([new(ClaimTypes.NameIdentifier, "owner")], "Test"));
        var view = Assert.IsType<ViewResult>(await controller.Advice(new(), default));
        var plan = Assert.IsType<TransitionPlan>(view.Model);
        Assert.NotNull(plan.AdviceError);
        Assert.Null(plan.Advice);
    }

    [Fact]
    public async Task RequestOwnerCanAcceptARecordedOfferAndCloseTheRequest()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options, new DatabaseProviderInfo(false));
        var board = new CommunityActionService(db);
        var id = await board.CreateAsync(new ActionRequestInput { Title = "Sort donations", Description = "Two boxes" }, "owner", default);

        Assert.Equal(Conflict, await board.AcceptAsync(id, "owner", "helper", default));
        Assert.Equal(Saved, await board.RespondAsync(id, "helper", "Helper", default));
        Assert.Equal(Conflict, await board.RespondAsync(id, "helper", "Helper", default));
        Assert.Equal(Forbidden, await board.AcceptAsync(id, "helper", "helper", default));
        Assert.Empty((await board.ReadAsync(id, "bystander", default))!.Responses);
        Assert.Equal(Saved, await board.AcceptAsync(id, "owner", "helper", default));
        Assert.Equal(Conflict, await board.RespondAsync(id, "bystander", "Bystander", default));
        Assert.Equal(Saved, await board.CloseAsync(id, "owner", default));

        var closed = Assert.Single(await board.ListAsync(default));
        Assert.True(closed.Closed);
        Assert.False(closed.HelpDelivered);
        Assert.Equal("helper", closed.AcceptedAccountId);
        Assert.Equal("helper", Assert.Single((await board.ReadAsync(id, "owner", default))!.Responses).AccountId);
    }

    [Fact]
    public async Task MemberOfferNeedsAnAcceptedResponseBeforeOwnerCanRecordDelivery()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options, new DatabaseProviderInfo(false));
        var board = new CommunityActionService(db);
        var id = await board.CreateAsync(new() { Title = "Bicycle repair", Description = "One flat tire" }, "owner", default, offer: true);

        Assert.Empty(await board.ListAsync(default));
        Assert.Equal(id, Assert.Single(await board.ListAsync(default, offers: true)).Id);
        Assert.Equal(Conflict, await board.CloseAsync(id, "owner", default, delivered: true));
        Assert.Equal(Saved, await board.RespondAsync(id, "recipient", "Recipient", default));
        Assert.Equal(Saved, await board.AcceptAsync(id, "owner", "recipient", default));
        Assert.Equal(Forbidden, await board.CloseAsync(id, "recipient", default, delivered: true));
        Assert.Equal(0, (await board.ReadMatchingOverviewAsync(default)).HelpDelivered);
        Assert.Equal(Saved, await board.CloseAsync(id, "owner", default, delivered: true));
        Assert.Equal(Conflict, await board.CloseAsync(id, "owner", default, delivered: true));
        Assert.Equal("Help delivered", (await board.ReadAsync(id, "owner", default))!.Status);
        Assert.Equal(1, (await board.ReadMatchingOverviewAsync(default)).HelpDelivered);
    }
}
