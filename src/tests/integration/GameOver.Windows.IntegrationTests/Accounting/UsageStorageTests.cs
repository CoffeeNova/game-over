using GameOver.Windows.Application.Accounting;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Domain;
using GameOver.Windows.Domain.Accounting;
using GameOver.Windows.IntegrationTests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Windows.IntegrationTests.Accounting;

public class UsageStorageTests
{
    private TempFolder _folder = null!;
    private LocalDatabase _database = null!;

    private const string Sid = "S-1-5-21-1-1-1-1001";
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
        var open = new UsageInterval(Sid, start, TimeSpan.FromSeconds(5.25));
        var closed = new UsageInterval(Sid, start, TimeSpan.FromSeconds(5));
        closed.Close();
        await Save(open, closed);

        // Act
        await using var scope = _database.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<UsageInterval>>();
        var intervals = await repository.List(new OpenUsageIntervals(), Token);

        // Assert
        var stored = intervals.ShouldHaveSingleItem();
        stored.Id.ShouldBe(open.Id);
        stored.Sid.ShouldBe(Sid);
        stored.StartedAt.ShouldBe(start);
        stored.Duration.ShouldBe(TimeSpan.FromSeconds(5.25));
        stored.IsClosed.ShouldBeFalse();
    }

    [Test]
    public async Task List_ReturnsAccount_WhenItIsControlled()
    {
        // Arrange
        await Save(new ControlledAccount(Sid));

        // Act
        await using var scope = _database.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<ControlledAccount>>();
        var accounts = await repository.List(new ControlledAccounts(), Token);

        // Assert
        accounts.ShouldHaveSingleItem().Sid.ShouldBe(Sid);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenSidIsControlledTwice()
    {
        // Arrange
        await Save(new ControlledAccount(Sid));

        // Act
        var exception = await Should.ThrowAsync<DbUpdateException>(() => Save(new ControlledAccount(Sid)));

        // Assert
        exception.InnerException.ShouldBeOfType<SqliteException>().SqliteExtendedErrorCode.ShouldBe(UniqueViolation);
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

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
