using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace GameOver.BuildingBlocks.IntegrationTests;

public abstract class PersistenceTestBase
{
    protected const string ModuleKey = "GameOver.BuildingBlocks.IntegrationTests";

    private ServiceProvider? _services;
    private NpgsqlDataSource? _dataSource;

    protected Guid FamilyId { get; } = Guid.CreateVersion7();

    protected FakeTimeProvider Time { get; private set; } = new();

    protected EventProbe Probe { get; private set; } = new();

    protected ServiceProvider Services => _services ?? throw new InvalidOperationException("Not set up.");

    [SetUp]
    public async Task SetUpServices()
    {
        // NUnit reuses one fixture instance for all tests of a class; state must be fresh per test.
        Time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        Probe = new EventProbe();
        _dataSource = NpgsqlDataSource.Create(PostgresFixture.ConnectionString);
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddSingleton(_dataSource);
        services.AddSingleton<TimeProvider>(Time);
        services.AddSingleton(Probe);
        services.AddDomainEventHandler<TestItemCreated, TestItemCreatedHandler>();
        services.AddDomainEventHandler<TestItemCreated, CreationFailingTestItemCreatedHandler>();
        services.AddBuildingBlocksInfrastructure();
        services.AddModuleDbContext<TestDbContext>(TestDbContext.Schema, ModuleKey);
        services.AddScoped<IRepository<TestItem>, EfRepository<TestItem, TestDbContext>>();
        services.AddScoped<IReadRepository<TestItem>, EfReadRepository<TestItem, TestDbContext>>();
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        await context.Database.EnsureCreatedAsync();
        await context.Database.ExecuteSqlRawAsync("TRUNCATE test.items");
    }

    [TearDown]
    public async Task TearDownServices()
    {
        if (_services is not null)
            await _services.DisposeAsync();
        if (_dataSource is not null)
            await _dataSource.DisposeAsync();
    }

    protected AsyncServiceScope CreateScope(params Guid[] familyIds)
    {
        var scope = Services.CreateAsyncScope();
        var ids = familyIds.Length == 0 ? [FamilyId] : familyIds;
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), ids);
        return scope;
    }

    protected AsyncServiceScope CreateAnonymousScope() => Services.CreateAsyncScope();

    protected Task Seed(params IEnumerable<TestItem> items) => Seed(CancellationToken.None, items);

    protected async Task Seed(CancellationToken cancellationToken, params IEnumerable<TestItem> items)
    {
        await using var scope = CreateAnonymousScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<TestItem>>();
        foreach (var item in items)
            repository.Add(item);
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(ModuleKey).SaveChanges(cancellationToken);
    }
}
