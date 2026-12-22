using GameOver.Windows.Domain;
using GameOver.Windows.Infrastructure.Data;
using GameOver.Windows.IntegrationTests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Windows.IntegrationTests.Data;

public class UnitOfWorkTests
{
    private TempFolder _folder = null!;

    [SetUp]
    public async Task SetUp()
    {
        _folder = new TempFolder();
        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync(Token);
    }

    [TearDown]
    public void TearDown()
    {
        SqliteConnection.ClearAllPools();
        _folder.Dispose();
    }

    [Test]
    public async Task SaveChanges_StoresAllAggregates_WhenEveryChangeIsValid()
    {
        // Act
        await AddBothAndSave(new Second(1));

        // Assert
        await AssertCounts(1, 1);
    }

    [Test]
    public async Task SaveChanges_StoresNothing_WhenOneChangeIsRejected()
    {
        // Act
        await Should.ThrowAsync<DbUpdateException>(() => AddBothAndSave(new Second(Second.Rejected)));

        // Assert
        await AssertCounts(0, 0);
    }

    private async Task AddBothAndSave(Second second)
    {
        await using var context = CreateContext();
        new EfRepository<First, TwoTablesDbContext>(context).Add(new First());
        new EfRepository<Second, TwoTablesDbContext>(context).Add(second);
        await new UnitOfWork<TwoTablesDbContext>(context).SaveChanges(Token);
    }

    private async Task AssertCounts(int first, int second)
    {
        await using var context = CreateContext();
        var firstRows = await context.Set<First>().CountAsync(Token);
        var secondRows = await context.Set<Second>().CountAsync(Token);
        firstRows.ShouldBe(first);
        secondRows.ShouldBe(second);
    }

    private TwoTablesDbContext CreateContext() =>
        new(
            new DbContextOptionsBuilder<TwoTablesDbContext>()
                .UseSqlite($"Data Source={Path.Combine(_folder.Path, "test.db")}")
                .Options
        );

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private sealed class First : AggregateRoot;

    private sealed class Second : AggregateRoot
    {
        public const int Rejected = -1;

        public Second(int value) => Value = value;

        public int Value { get; private init; }
    }

    private sealed class TwoTablesDbContext : DbContext
    {
        public TwoTablesDbContext(DbContextOptions<TwoTablesDbContext> options)
            : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<First>().Property(first => first.Id).ValueGeneratedNever();
            modelBuilder.Entity<Second>().Property(second => second.Id).ValueGeneratedNever();
            modelBuilder.Entity<Second>().ToTable(table => table.HasCheckConstraint("positive", "Value > 0"));
        }
    }
}
