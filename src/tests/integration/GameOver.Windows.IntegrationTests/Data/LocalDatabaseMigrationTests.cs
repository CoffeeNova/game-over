using GameOver.Windows.Infrastructure.Data;
using GameOver.Windows.IntegrationTests.Hosting;
using GameOver.Windows.IntegrationTests.Support;
using GameOver.Windows.Service.Bootstrap;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GameOver.Windows.IntegrationTests.Data;

public class LocalDatabaseMigrationTests
{
    private ServiceHostFolders _folders = null!;

    [SetUp]
    public void SetUp() => _folders = new ServiceHostFolders();

    [TearDown]
    public void TearDown() => _folders.Dispose();

    [Test]
    public async Task StartAsync_CreatesSchema_WhenDatabaseIsNew()
    {
        // Act
        await using var database = await Migrate();

        // Assert
        var historyRows = await database.Scalar("SELECT COUNT(*) FROM \"__EFMigrationsHistory\"", Token);
        historyRows.ShouldBe(3);
        var columns = await database.Scalar(
            "SELECT COUNT(*) FROM pragma_table_info('device_credentials') WHERE name IN ('id', 'protected_key', 'written_at')",
            Token
        );
        columns.ShouldBe(3);
    }

    [Test]
    public async Task StartAsync_WritesNothing_WhenNoMigrationIsPending()
    {
        // Arrange
        string databasePath;
        await using (var first = await Migrate())
            databasePath = first.DatabasePath;
        var written = File.GetLastWriteTimeUtc(databasePath);

        // Act
        await using var second = await Migrate();

        // Assert
        File.GetLastWriteTimeUtc(databasePath).ShouldBe(written);
        var historyRows = await second.Scalar("SELECT COUNT(*) FROM \"__EFMigrationsHistory\"", Token);
        historyRows.ShouldBe(3);
    }

    [Test]
    public async Task StartAsync_KeepsIntervals_WhenUpgradingFromPreviousSchema()
    {
        // Arrange
        await MigrateToPreviousSchema();

        // Act
        await using var database = await Migrate();

        // Assert
        var intervals = await database.Intervals(Token);
        intervals.ShouldHaveSingleItem().ProvisionalRun.ShouldBeNull();
        var clockStates = await database.Scalar("SELECT COUNT(*) FROM clock_state", Token);
        clockStates.ShouldBe(1);
    }

    [Test]
    public async Task StartAsync_Succeeds_WhenDatabaseHasUnknownLaterMigration()
    {
        // Arrange
        await using (var first = await Migrate())
        {
            await first.Execute(
                "INSERT INTO \"__EFMigrationsHistory\" (migration_id, product_version) VALUES ('29991231000000_FromNewerRelease', '99.0.0')",
                Token
            );
            await first.Execute(
                "INSERT INTO device_credentials (id, protected_key, written_at) VALUES ('00000000-0000-0000-0000-000000000001', x'0102', '2030-01-01 00:00:00+00:00')",
                Token
            );
        }

        // Act
        await using var second = await Migrate();

        // Assert
        var historyRows = await second.Scalar("SELECT COUNT(*) FROM \"__EFMigrationsHistory\"", Token);
        historyRows.ShouldBe(4);
        var credentialRows = await second.Scalar("SELECT COUNT(*) FROM device_credentials", Token);
        credentialRows.ShouldBe(1);
    }

    [Test]
    public async Task StartAsync_Completes_WhenStaleMigrationLockExists()
    {
        // Arrange
        await using (var first = await Migrate())
        {
            await first.Execute("DROP TABLE device_credentials", Token);
            await first.Execute("DROP TABLE controlled_accounts", Token);
            await first.Execute("DROP TABLE usage_intervals", Token);
            await first.Execute("DROP TABLE clock_state", Token);
            await first.Execute("DELETE FROM \"__EFMigrationsHistory\"", Token);
            await first.Execute(
                "INSERT INTO \"__EFMigrationsLock\" (\"Id\", \"Timestamp\") VALUES (1, '2030-01-01 00:00:00')",
                Token
            );
        }

        // Act
        await using var second = await Migrate();

        // Assert
        var lockRows = await second.Scalar("SELECT COUNT(*) FROM \"__EFMigrationsLock\"", Token);
        lockRows.ShouldBe(0);
        var historyRows = await second.Scalar("SELECT COUNT(*) FROM \"__EFMigrationsHistory\"", Token);
        historyRows.ShouldBe(3);
    }

    [Test]
    public void CreateBuilder_RegistersMigrationAsFirstHostedService_WhenHostIsBuilt()
    {
        // Arrange
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Act
        using var host = builder.Build();

        // Assert
        host.Services.GetServices<IHostedService>().First().ShouldBeOfType<LocalDatabaseMigration>();
    }

    private Task<LocalDatabase> Migrate() => LocalDatabase.Migrate(_folders.Paths.DataRoot, Token);

    private async Task MigrateToPreviousSchema()
    {
        var options = new DbContextOptionsBuilder<LocalDbContext>();
        LocalDbContext.Configure(options, Path.Combine(_folders.Paths.DataRoot, LocalDbContext.FileName));
        await using var context = new LocalDbContext(options.Options);
        await context.GetService<IMigrator>().MigrateAsync("20261224005126_AddUsageAccounting", Token);
        await context.Database.ExecuteSqlRawAsync(
            "INSERT INTO usage_intervals (id, sid, started_at, duration, is_closed) VALUES ('0193A000-0000-7000-8000-000000000001', 'S-1-5-21-1-1-1-1001', '2026-12-24 10:00:00+00:00', '00:00:05', 1)",
            Token
        );
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;
}
