using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class RemovedAccountsCleanupJobTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
    private GameOverFactory? _factory;
    private int _nextSid;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var database = await MigratedDatabase.Create();
        _factory = new GameOverFactory(database.ConnectionString, services =>
            services.AddSingleton<TimeProvider>(new FakeTimeProvider(_now))
        );
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        if (_factory is not null)
            await _factory.DisposeAsync();
    }

    [Test]
    public async Task Run_DeletesAccount_WhenRemovedExactly90DaysAgo()
    {
        // Arrange
        var first = await RegisteredDevices.CreateAndSave(Services, Guid.NewGuid());
        var second = await RegisteredDevices.CreateAndSave(Services, Guid.NewGuid());
        await StoredAccounts.Save(Services, Removed(first, _now.AddDays(-90)), Removed(second, _now.AddDays(-90)));

        // Act
        await RunCleanup();

        // Assert
        var firstRows = await Rows(first);
        var secondRows = await Rows(second);
        firstRows.ShouldBeEmpty();
        secondRows.ShouldBeEmpty();
    }

    [Test]
    public async Task Run_KeepsAccount_WhenRemovedLessThan90DaysAgo()
    {
        // Arrange
        var device = await RegisteredDevices.CreateAndSave(Services, Guid.NewGuid());
        await StoredAccounts.Save(Services, Removed(device, _now.AddDays(-90).AddSeconds(1)));

        // Act
        await RunCleanup();

        // Assert
        var rows = await Rows(device);
        rows.ShouldHaveSingleItem();
    }

    [Test]
    public async Task Run_KeepsAccount_WhenPresent()
    {
        // Arrange
        var device = await RegisteredDevices.CreateAndSave(Services, Guid.NewGuid());
        await StoredAccounts.Save(Services, Present(device));

        // Act
        await RunCleanup();

        // Assert
        var rows = await Rows(device);
        rows.ShouldHaveSingleItem();
    }

    [Test]
    public async Task Run_KeepsAccount_WhenReportOfDeviceIsRunning()
    {
        // Arrange
        var locked = await RegisteredDevices.CreateAndSave(Services, Guid.NewGuid());
        var free = await RegisteredDevices.CreateAndSave(Services, Guid.NewGuid());
        await StoredAccounts.Save(Services, Removed(locked, _now.AddDays(-91)), Removed(free, _now.AddDays(-91)));
        await using var report = await StoredAccounts.Lock(Services, locked.Id);

        // Act
        await RunCleanup();

        // Assert
        var lockedRows = await Rows(locked);
        var freeRows = await Rows(free);
        lockedRows.ShouldHaveSingleItem();
        freeRows.ShouldBeEmpty();
    }

    [Test]
    public async Task Run_IsIdempotent_WhenRunTwice()
    {
        // Arrange
        var device = await RegisteredDevices.CreateAndSave(Services, Guid.NewGuid());
        var kept = Present(device);
        await StoredAccounts.Save(Services, Removed(device, _now.AddDays(-91)), kept);
        await RunCleanup();

        // Act
        await RunCleanup();

        // Assert
        var rows = await Rows(device);
        rows.ShouldHaveSingleItem().Id.ShouldBe(kept.Id);
    }

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    private IServiceProvider Services => _factory.ShouldNotBeNull().Services;

    private DeviceAccount Present(Device device) => StoredAccounts.Create(device, $"S-1-5-21-1-2-3-{++_nextSid}");

    private DeviceAccount Removed(Device device, DateTimeOffset removedAt)
    {
        var account = Present(device);
        account.MarkRemoved(removedAt);
        return account;
    }

    private Task<IReadOnlyList<DeviceAccount>> Rows(Device device) =>
        StoredAccounts.List(Services, device.FamilyId, device.Id);

    private async Task RunCleanup()
    {
        await using var scope = Services.CreateAsyncScope();
        var job = scope
            .ServiceProvider.GetServices<ICleanupJob>()
            .SingleOrDefault(job => job.Name == "devices-accounts");
        await job.ShouldNotBeNull("Devices must register the account cleanup job.").Run(CancellationToken);
    }
}
