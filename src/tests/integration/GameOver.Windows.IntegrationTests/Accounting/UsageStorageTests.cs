using Ardalis.Specification;
using Ardalis.Specification.EntityFrameworkCore;
using GameOver.Windows.Application.Accounting;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Domain;
using GameOver.Windows.Domain.Accounting;
using GameOver.Windows.Infrastructure.Data;
using GameOver.Windows.IntegrationTests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static GameOver.Windows.IntegrationTests.Support.TestSids;

namespace GameOver.Windows.IntegrationTests.Accounting;

public class UsageStorageTests
{
    private TempFolder _folder = null!;
    private LocalDatabase _database = null!;

    private const int UniqueViolation = 2067;

    [SetUp]
    public async Task SetUp()
    {
        _folder = new TempFolder();
        _database = await LocalDatabase.Migrate(_folder.Path, Token);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _database.DisposeAsync();
        _folder.Dispose();
    }

    [Test]
    public async Task List_ReturnsOnlyOpenIntervals_WhenSomeAreClosed()
    {
        // Arrange
        var start = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var open = new UsageInterval(SidA, start, TimeSpan.FromSeconds(5.25));
        var closed = new UsageInterval(SidA, start, TimeSpan.FromSeconds(5));
        closed.Close();
        await Save(open, closed);

        // Act
        await using var scope = _database.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<UsageInterval>>();
        var intervals = await repository.List(new OpenUsageIntervals(), Token);

        // Assert
        var stored = intervals.ShouldHaveSingleItem();
        stored.Id.ShouldBe(open.Id);
        stored.Sid.ShouldBe(SidA);
        stored.StartedAt.ShouldBe(start);
        stored.Duration.ShouldBe(TimeSpan.FromSeconds(5.25));
        stored.IsClosed.ShouldBeFalse();
    }

    [Test]
    public async Task List_SearchesTheOpenIntervalIndex_WhenOpenIntervalsAreRead()
    {
        // Arrange
        await using var scope = _database.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var query = SpecificationEvaluator.Default.GetQuery(context.Set<UsageInterval>(), new OpenUsageIntervals());

        // Act
        var plan = await _database.QueryPlan(query.ToQueryString(), Token);

        // Assert
        plan.ShouldContain("ix_usage_intervals_is_closed");
    }

    [Test]
    public async Task List_ReturnsIntervalsOfRun_WhenOtherRunsExist()
    {
        // Arrange
        var run = Guid.NewGuid();
        var expected = Interval(SidA, run);
        await Save(expected, Interval(SidA, Guid.NewGuid()), Interval(SidA, null));

        // Act
        await using var scope = _database.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<UsageInterval>>();
        var intervals = await repository.List(new ProvisionalUsageIntervals(run), Token);

        // Assert
        var stored = intervals.ShouldHaveSingleItem();
        stored.Id.ShouldBe(expected.Id);
        stored.ProvisionalRun.ShouldBe(run);
    }

    [Test]
    public async Task List_ReturnsIntervalsOfAccount_WhenOthersExist()
    {
        // Arrange
        var expected = Interval(SidA, null);
        await Save(expected, Interval(SidB, null));

        // Act
        await using var scope = _database.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<UsageInterval>>();
        var intervals = await repository.List(new AccountUsageIntervals(SidA), Token);

        // Assert
        intervals.ShouldHaveSingleItem().Id.ShouldBe(expected.Id);
    }

    [Test]
    public async Task List_SearchesTheProvisionalRunIndex_WhenIntervalsOfRunAreRead()
    {
        // Act
        var plan = await _database.QueryPlan(
            context => Query(context, new ProvisionalUsageIntervals(Guid.NewGuid())),
            Token
        );

        // Assert
        plan.ShouldContain("ix_usage_intervals_provisional_run");
    }

    [Test]
    public async Task List_SearchesTheSidIndex_WhenIntervalsOfAccountAreRead()
    {
        // Act
        var plan = await _database.QueryPlan(context => Query(context, new AccountUsageIntervals(SidA)), Token);

        // Assert
        plan.ShouldContain("ix_usage_intervals_sid");
    }

    [Test]
    public async Task List_ReturnsAccount_WhenItIsControlled()
    {
        // Arrange
        await Save(new ControlledAccount(SidA));

        // Act
        await using var scope = _database.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<ControlledAccount>>();
        var accounts = await repository.List(new ControlledAccounts(), Token);

        // Assert
        accounts.ShouldHaveSingleItem().Sid.ShouldBe(SidA);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenSidIsControlledTwice()
    {
        // Arrange
        await Save(new ControlledAccount(SidA));

        // Act
        var exception = await Should.ThrowAsync<DbUpdateException>(() => Save(new ControlledAccount(SidA)));

        // Assert
        exception.InnerException.ShouldBeOfType<SqliteException>().SqliteExtendedErrorCode.ShouldBe(UniqueViolation);
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static UsageInterval Interval(string sid, Guid? run) =>
        new(sid, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), TimeSpan.FromSeconds(5), run);

    private static IQueryable<UsageInterval> Query(
        LocalDbContext context,
        ISpecification<UsageInterval> specification
    ) => SpecificationEvaluator.Default.GetQuery(context.Set<UsageInterval>(), specification);

    private async Task Save<T>(params T[] aggregates)
        where T : AggregateRoot
    {
        await using var scope = _database.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<T>>();
        foreach (var aggregate in aggregates)
            repository.Add(aggregate);

        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChanges(Token);
    }
}
