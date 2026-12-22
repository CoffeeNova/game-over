using System.Text;
using GameOver.Windows.Application.Credentials;
using GameOver.Windows.Application.Data;
using GameOver.Windows.IntegrationTests.Hosting;
using GameOver.Windows.IntegrationTests.Support;
using GameOver.Windows.Service.Bootstrap;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GameOver.Windows.IntegrationTests.Credentials;

public class DeviceCredentialsTests
{
    private static readonly byte[] _first = Encoding.UTF8.GetBytes("first private key");
    private static readonly byte[] _second = Encoding.UTF8.GetBytes("second private key");

    private ServiceHostFolders _folders = null!;
    private LocalDatabase _database = null!;
    private IHost _host = null!;

    [SetUp]
    public async Task SetUp()
    {
        _folders = new ServiceHostFolders();
        _database = await LocalDatabase.Migrate(_folders.Paths.DataRoot, Token);
        _host = BuildHost();
    }

    [TearDown]
    public async Task TearDown()
    {
        _host.Dispose();
        await _database.DisposeAsync();
        _folders.Dispose();
    }

    [Test]
    public async Task Load_ReturnsNotPaired_WhenNothingIsStored()
    {
        // Act
        var result = await Load(_host);

        // Assert
        result.Value.ShouldBeOfType<DeviceNotPaired>();
    }

    [Test]
    public async Task Save_StoresNothing_WhenOperationIsNotCommitted()
    {
        // Act
        await using (var scope = _host.Services.CreateAsyncScope())
            await Save(scope, _first);

        // Assert
        var rows = await CountRows();
        rows.ShouldBe(0);
    }

    [Test]
    public async Task Save_KeepsStoredKey_WhenReplacementIsNotCommitted()
    {
        // Arrange
        await SaveAndCommit(_first);

        // Act
        await using (var scope = _host.Services.CreateAsyncScope())
            await Save(scope, _second);

        // Assert
        await AssertOnlyStored(_host, _first);
    }

    [Test]
    public async Task Save_LeavesOneRowWithLastKey_WhenCalledInTwoOperations()
    {
        // Act
        await SaveAndCommit(_first);
        await SaveAndCommit(_second);

        // Assert
        await AssertOnlyStored(_host, _second);
    }

    [Test]
    public async Task Save_LeavesOneRowWithLastKey_WhenCalledTwiceInOneOperation()
    {
        // Act
        await SaveAndCommit(_first, _second);

        // Assert
        await AssertOnlyStored(_host, _second);
    }

    [Test]
    public async Task Load_ReturnsStoredKey_WhenHostIsRecreated()
    {
        // Arrange
        await SaveAndCommit(_first);
        using var other = BuildHost();

        // Act and assert
        await AssertOnlyStored(other, _first);
    }

    private async Task SaveAndCommit(params byte[][] keys)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        foreach (var key in keys)
            await Save(scope, key);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChanges(Token);
    }

    private static Task Save(AsyncServiceScope scope, byte[] key) =>
        scope.ServiceProvider.GetRequiredService<IDeviceCredentials>().Save(new DeviceCredential(key), Token);

    private static async Task<LoadDeviceCredentialResult> Load(IHost host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDeviceCredentials>().Load(Token);
    }

    private async Task AssertOnlyStored(IHost host, byte[] key)
    {
        var result = await Load(host);
        result.Value.ShouldBeOfType<DeviceCredential>().PrivateKeyPkcs8.ShouldBe(key);
        var rows = await CountRows();
        rows.ShouldBe(1);
    }

    private Task<long> CountRows() => _database.Scalar("SELECT COUNT(*) FROM device_credentials", Token);

    private IHost BuildHost() => ServiceHostFactory.CreateBuilder([], _folders.Paths).Build();

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;
}
