using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace GameOver.BuildingBlocks.IntegrationTests;

public abstract class DataTestBase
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
        _services = BuildServices(_dataSource);

        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        await context.Database.EnsureCreatedAsync();
        await context.Database.ExecuteSqlRawAsync("TRUNCATE test.items, test.groups, test.outbox_messages");
    }

    [TearDown]
    public async Task TearDownServices()
    {
        if (_services is not null)
            await _services.DisposeAsync();
        if (_dataSource is not null)
            await _dataSource.DisposeAsync();
    }

    protected virtual void ConfigureServices(IServiceCollection services) { }

    protected ServiceProvider BuildServices(NpgsqlDataSource dataSource)
    {
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddSingleton(dataSource);
        services.AddSingleton<TimeProvider>(Time);
        services.AddSingleton(Probe);
        services.AddDomainEventHandler<TestItemCreated, TestItemCreatedHandler>();
        services.AddDomainEventHandler<TestItemCreated, CreationFailingTestItemCreatedHandler>();
        services.AddBuildingBlocksInfrastructure();
        services.AddModuleDbContext<TestDbContext>(TestDbContext.Schema, ModuleKey);
        services.AddScoped<IRepository<TestItem>, EfRepository<TestItem, TestDbContext>>();
        services.AddScoped<IReadRepository<TestItem>, EfReadRepository<TestItem, TestDbContext>>();
        ConfigureServices(services);
        return services.BuildServiceProvider();
    }

    protected AsyncServiceScope CreateScope(params Guid[] familyIds)
    {
        var ids = familyIds.Length == 0 ? [FamilyId] : familyIds;
        return CreateCallerScope(new ParentCaller(Guid.NewGuid()), ids);
    }

    protected AsyncServiceScope CreateAnonymousScope() => Services.CreateAsyncScope();

    // CreateScope falls back to FamilyId when it gets no IDs; this scope has a parent and genuinely no families.
    protected AsyncServiceScope CreateScopeWithoutFamilies() => CreateCallerScope(new ParentCaller(Guid.NewGuid()), []);

    protected AsyncServiceScope CreateDeviceScope(params Guid[] familyIds) =>
        CreateCallerScope(new DeviceCaller(Guid.NewGuid()), familyIds);

    protected AsyncServiceScope CreateSystemScope(params Guid[] familyIds) =>
        CreateCallerScope(new SystemCaller(), familyIds);

    protected Task Seed(params IEnumerable<TestItem> items) => Seed(CancellationToken.None, items);

    protected async Task Seed(CancellationToken cancellationToken, params IEnumerable<TestItem> items)
    {
        var seeded = items.ToList();
        await using var scope = CreateScope([.. seeded.Select(item => item.FamilyId).Distinct()]);
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<TestItem>>();
        foreach (var item in seeded)
            repository.Add(item);
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(ModuleKey).SaveChanges(cancellationToken);
    }

    protected static TestDbContext Context(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<TestDbContext>();

    protected static Task Save(AsyncServiceScope scope) =>
        scope
            .ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(ModuleKey)
            .SaveChanges(TestContext.CurrentContext.CancellationToken);

    private AsyncServiceScope CreateCallerScope(Caller caller, IReadOnlyList<Guid> familyIds)
    {
        var scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICallerContextWriter>().Initialize(caller, familyIds);
        return scope;
    }
}
