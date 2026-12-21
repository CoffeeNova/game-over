using System.Globalization;
using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.IntegrationTests.Hosting;
using GameOver.Windows.Service.Bootstrap;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GameOver.Windows.IntegrationTests.Data;

public class LocalDatabaseMigrationTests
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

    private ServiceHostFolders _folders = null!;

    private string DatabasePath => Path.Combine(_folders.Paths.DataRoot, "gameover.db");

    [SetUp]
    public void SetUp() => _folders = new ServiceHostFolders();

    [TearDown]
    public void TearDown()
    {
        SqliteConnection.ClearAllPools();
        _folders.Dispose();
    }

    [Test]
    public async Task StartAsync_CreatesSchema_WhenDatabaseIsNew()
    {
        // Act
        await Start();

        // Assert
        Scalar("SELECT COUNT(*) FROM \"__EFMigrationsHistory\"").ShouldBe(1);
        Scalar(
                "SELECT COUNT(*) FROM pragma_table_info('device_credentials') WHERE name IN ('id', 'protected_key', 'written_at')"
            )
            .ShouldBe(3);
    }

    [Test]
    public async Task StartAsync_WritesNothing_WhenNoMigrationIsPending()
    {
        // Arrange
        await Start();
        SqliteConnection.ClearAllPools();
        var written = File.GetLastWriteTimeUtc(DatabasePath);

        // Act
        await Start();

        // Assert
        SqliteConnection.ClearAllPools();
        File.GetLastWriteTimeUtc(DatabasePath).ShouldBe(written);
        Scalar("SELECT COUNT(*) FROM \"__EFMigrationsHistory\"").ShouldBe(1);
    }

    [Test]
    public async Task StartAsync_Succeeds_WhenDatabaseHasUnknownLaterMigration()
    {
        // Arrange
        await Start();
        Execute(
            "INSERT INTO \"__EFMigrationsHistory\" (migration_id, product_version) VALUES ('29991231000000_FromNewerRelease', '99.0.0')"
        );
        Execute(
            "INSERT INTO device_credentials (id, protected_key, written_at) VALUES (1, x'0102', '2030-01-01 00:00:00+00:00')"
        );

        // Act
        await Start();

        // Assert
        Scalar("SELECT COUNT(*) FROM \"__EFMigrationsHistory\"").ShouldBe(2);
        Scalar("SELECT COUNT(*) FROM device_credentials").ShouldBe(1);
    }

    [Test]
    public async Task StartAsync_Completes_WhenStaleMigrationLockExists()
    {
        // Arrange
        await Start();
        Execute("DROP TABLE device_credentials");
        Execute("DELETE FROM \"__EFMigrationsHistory\"");
        Execute("INSERT INTO \"__EFMigrationsLock\" (\"Id\", \"Timestamp\") VALUES (1, '2030-01-01 00:00:00')");

        // Act
        await Start();

        // Assert
        Scalar("SELECT COUNT(*) FROM \"__EFMigrationsLock\"").ShouldBe(0);
        Scalar("SELECT COUNT(*) FROM \"__EFMigrationsHistory\"").ShouldBe(1);
    }

    [Test]
    public void CreateBuilder_RegistersMigrationAsFirstHostedService_WhenHostIsBuilt()
    {
        // Arrange
        var builder = ServiceHostFactory.CreateBuilder([], _folders.Paths);

        // Act
        using var host = builder.Build();

        // Assert
        host.Services.GetServices<IHostedService>().First().GetType().Name.ShouldBe("LocalDatabaseMigration");
    }

    private async Task Start()
    {
        var services = new ServiceCollection().AddLogging().AddWindowsInfrastructure(_folders.Paths.DataRoot);
        await using var provider = services.BuildServiceProvider();
        var migration = provider
            .GetServices<IHostedService>()
            .Single(service => service.GetType().Name == "LocalDatabaseMigration");
        using var cancellation = new CancellationTokenSource(_timeout);
        await migration.StartAsync(cancellation.Token);
    }

    private long Scalar(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private void Execute(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
