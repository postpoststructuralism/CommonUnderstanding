using CommonUnderstanding.Data;
using CommonUnderstanding.Models.CommunityAction;
using CommonUnderstanding.Services;
using Microsoft.EntityFrameworkCore;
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
        Assert.Equal("helper", closed.AcceptedAccountId);
        Assert.Equal("helper", Assert.Single((await board.ReadAsync(id, "owner", default))!.Responses).AccountId);
    }
}
