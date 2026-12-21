using GameOver.Windows.Application.Credentials;
using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.IntegrationTests.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GameOver.Windows.IntegrationTests.Credentials;

public class DeviceCredentialRecordsTests
{
    private ServiceHostFolders _folders = null!;
    private ServiceProvider _provider = null!;

    [SetUp]
    public async Task SetUp()
    {
        _folders = new ServiceHostFolders();
        _provider = new ServiceCollection()
            .AddLogging()
            .AddWindowsInfrastructure(_folders.Paths.DataRoot)
            .BuildServiceProvider();
        var migration = _provider
            .GetServices<IHostedService>()
            .Single(service => service.GetType().Name == "LocalDatabaseMigration");
        await migration.StartAsync(CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
        _folders.Dispose();
    }

    [Test]
    public async Task Read_ReturnsNull_WhenNothingIsStored()
    {
        // Act
        var blob = await Records().Read(CancellationToken.None);

        // Assert
        blob.ShouldBeNull();
    }

    [Test]
    public async Task Write_OverwritesSingleRow_WhenCalledTwice()
    {
        // Arrange
        var records = Records();
        await records.Write([1, 2, 3], CancellationToken.None);

        // Act
        await records.Write([4, 5], CancellationToken.None);

        // Assert
        var blob = await records.Read(CancellationToken.None);
        blob.ShouldBe([4, 5]);
        RowCount().ShouldBe(1);
    }

    [Test]
    public async Task Read_ReturnsBlobOfEarlierContext_WhenProviderIsRecreated()
    {
        // Arrange
        await Records().Write([7, 7, 7], CancellationToken.None);
        await using var other = new ServiceCollection()
            .AddLogging()
            .AddWindowsInfrastructure(_folders.Paths.DataRoot)
            .BuildServiceProvider();

        // Act
        var blob = await other.GetRequiredService<IDeviceCredentialRecords>().Read(CancellationToken.None);

        // Assert
        blob.ShouldBe([7, 7, 7]);
    }

    private IDeviceCredentialRecords Records() => _provider.GetRequiredService<IDeviceCredentialRecords>();

    private long RowCount()
    {
        using var connection = new SqliteConnection(
            $"Data Source={Path.Combine(_folders.Paths.DataRoot, "gameover.db")};Pooling=False"
        );
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM device_credentials";
        return (long)command.ExecuteScalar()!;
    }
}
