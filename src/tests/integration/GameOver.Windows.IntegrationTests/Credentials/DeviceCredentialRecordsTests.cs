using GameOver.Windows.Application.Credentials;
using GameOver.Windows.IntegrationTests.Hosting;
using GameOver.Windows.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Windows.IntegrationTests.Credentials;

public class DeviceCredentialRecordsTests
{
    private ServiceHostFolders _folders = null!;
    private LocalDatabase _database = null!;

    [SetUp]
    public async Task SetUp()
    {
        _folders = new ServiceHostFolders();
        _database = await LocalDatabase.Migrate(_folders.Paths.DataRoot, CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _database.DisposeAsync();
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
        var rows = await _database.Scalar("SELECT COUNT(*) FROM device_credentials", Token);
        rows.ShouldBe(1);
    }

    [Test]
    public async Task Read_ReturnsBlobOfEarlierContext_WhenProviderIsRecreated()
    {
        // Arrange
        await Records().Write([7, 7, 7], CancellationToken.None);
        await using var other = await LocalDatabase.Migrate(_folders.Paths.DataRoot, CancellationToken.None);

        // Act
        var blob = await other.Services.GetRequiredService<IDeviceCredentialRecords>().Read(CancellationToken.None);

        // Assert
        blob.ShouldBe([7, 7, 7]);
    }

    private IDeviceCredentialRecords Records() => _database.Services.GetRequiredService<IDeviceCredentialRecords>();

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;
}
