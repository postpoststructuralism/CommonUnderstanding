using CommonUnderstanding.Data;
using CommonUnderstanding.Models.Social;
using CommonUnderstanding.Services.Social;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonUnderstanding.Tests.Services;

public sealed class WorldviewClassifierPersistenceTests
{
    [Fact]
    public async Task AddChainAsync_PersistsClassifierVectorAndArgumentValues()
    {
        var factory = CreateFactory();
        var worldviewId = Guid.NewGuid();
        var chainId = Guid.NewGuid();
        await SeedAsync(factory, worldviewId, chainId);
        var expectedVector = Enumerable.Repeat(0.25d, SchwartzVectorCalculator.Dimensions.Length).ToArray();
        string[][]? classifiedValues = null;
        var service = CreateService(factory, new StubClassifierClient
        {
            Compute = (values, _) =>
            {
                classifiedValues = values.Select(argumentValues => argumentValues!.ToArray()).ToArray();
                return expectedVector;
            }
        });

        Assert.True(await service.AddChainAsync(worldviewId, chainId, "owner"));

        await using var db = await factory.CreateDbContextAsync();
        var worldview = await db.Worldviews.SingleAsync(item => item.Id == worldviewId);
        Assert.Equal(expectedVector, worldview.SchwartzVector);
        Assert.Equal(new[] { "Power" }, Assert.Single(classifiedValues!));
        Assert.Single(await db.WorldviewChains.Where(link => link.WorldviewId == worldviewId).ToListAsync());
    }

    [Fact]
    public async Task AddChainAsync_DoesNotPersistChainWhenClassifierFails()
    {
        var factory = CreateFactory();
        var worldviewId = Guid.NewGuid();
        var chainId = Guid.NewGuid();
        await SeedAsync(factory, worldviewId, chainId);
        var service = CreateService(factory, new StubClassifierClient
        {
            Compute = (_, _) => throw new InvalidOperationException("Classifier unavailable.")
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AddChainAsync(worldviewId, chainId, "owner"));

        await using var db = await factory.CreateDbContextAsync();
        Assert.Empty(await db.WorldviewChains.Where(link => link.WorldviewId == worldviewId).ToListAsync());
    }

    [Fact]
    public async Task RemoveChainAsync_DoesNotPersistRemovalWhenClassifierFails()
    {
        var factory = CreateFactory();
        var worldviewId = Guid.NewGuid();
        var chainId = Guid.NewGuid();
        await SeedAsync(factory, worldviewId, chainId, includeLink: true);
        var service = CreateService(factory, new StubClassifierClient
        {
            Compute = (_, _) => throw new InvalidOperationException("Classifier unavailable.")
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RemoveChainAsync(worldviewId, chainId, "owner"));

        await using var db = await factory.CreateDbContextAsync();
        Assert.Single(await db.WorldviewChains.Where(link => link.WorldviewId == worldviewId).ToListAsync());
    }

    private static WorldviewService CreateService(
        IDbContextFactory<ApplicationDbContext> factory,
        ISchwartzClassifierClient classifier) =>
        new(factory, null!, null!, classifier, NullLogger<WorldviewService>.Instance);

    private static TestDbFactory CreateFactory()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TestDbFactory(options);
    }

    private static async Task SeedAsync(
        TestDbFactory factory,
        Guid worldviewId,
        Guid chainId,
        bool includeLink = false)
    {
        var argumentId = Guid.NewGuid();
        await using var db = await factory.CreateDbContextAsync();
        var worldview = new Worldview { Id = worldviewId, UserId = "owner", Title = "Test worldview" };
        var chain = new ArgumentChain
        {
            Id = chainId,
            UserId = "owner",
            Title = "Test chain",
            RootArgumentId = argumentId,
            IsPublic = true,
            ArgumentIds = [argumentId]
        };
        db.Worldviews.Add(worldview);
        db.ArgumentChains.Add(chain);
        db.SocialArguments.Add(new SocialArgument
        {
            Id = argumentId,
            UserId = "owner",
            Title = "Test argument",
            WarrantText = "A test warrant",
            SchwartzValues = ["Power"],
            Embedding = [1f, 0f]
        });
        if (includeLink)
        {
            db.WorldviewChains.Add(new WorldviewChain
            {
                WorldviewId = worldviewId,
                ArgumentChainId = chainId,
                OrderIndex = 0
            });
        }

        await db.SaveChangesAsync();
    }

    private sealed class StubClassifierClient : ISchwartzClassifierClient
    {
        public bool IsRemoteConfigured => true;
        public Func<IEnumerable<IEnumerable<string>?>, CancellationToken, double[]> Compute { get; init; } =
            (_, _) => new double[SchwartzVectorCalculator.Dimensions.Length];

        public Task<double[]> ComputeAsync(
            IEnumerable<IEnumerable<string>?> argumentValues,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Compute(argumentValues, cancellationToken));
    }

    private sealed class TestDbFactory(DbContextOptions<ApplicationDbContext> options)
        : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext() => new(options, new DatabaseProviderInfo(isPostgres: false));

        public Task<ApplicationDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }
}
