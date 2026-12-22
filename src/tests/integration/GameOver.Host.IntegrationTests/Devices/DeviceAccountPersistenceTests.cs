using GameOver.Devices.Domain.Devices;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class DeviceAccountPersistenceTests
{
    private const string Sid = "S-1-5-21-1-2-3-1001";
    private const string Name = "PrivateName 815";
    private GameOverFactory? _factory;

    private IServiceProvider Services => _factory.ShouldNotBeNull().Services;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var database = await MigratedDatabase.Create();
        _factory = new GameOverFactory(
            database.ConnectionString,
            services => services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging())
        );
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        if (_factory is not null)
            await _factory.DisposeAsync();
    }

    [Test]
    public async Task SaveChanges_StoresAccount_WhenWrittenThroughOwnFamilyScope()
    {
        // Arrange
        var device = await SaveDevice(Guid.NewGuid());
        var account = StoredAccounts.Create(device, Sid, Name, isAdmin: true);

        // Act
        await StoredAccounts.Save(Services, account);

        // Assert
        var rows = await StoredAccounts.List(Services, device.FamilyId, device.Id);
        var stored = rows.ShouldHaveSingleItem();
        stored.Id.ShouldBe(account.Id);
        stored.FamilyId.ShouldBe(device.FamilyId);
        stored.Sid.ShouldBe(Sid);
        stored.DisplayName.ShouldBe(Name);
        stored.IsAdmin.ShouldBeTrue();
        stored.ChildId.ShouldBeNull();
        stored.RemovedAt.ShouldBeNull();
    }

    [Test]
    public async Task List_ReturnsNothing_WhenReadThroughOtherFamilyScope()
    {
        // Arrange
        var device = await SaveDevice(Guid.NewGuid());
        await StoredAccounts.Save(Services, StoredAccounts.Create(device, Sid));

        // Act
        var rows = await StoredAccounts.List(Services, Guid.NewGuid(), device.Id);

        // Assert
        rows.ShouldBeEmpty();
    }

    [Test]
    public async Task SaveChanges_Throws_WhenSidExistsOnDevice()
    {
        // Arrange
        var device = await SaveDevice(Guid.NewGuid());
        await StoredAccounts.Save(Services, StoredAccounts.Create(device, Sid, Name));
        Services.GetRequiredService<FakeLogCollector>().Clear();

        // Act
        var save = () => StoredAccounts.Save(Services, StoredAccounts.Create(device, Sid, Name));

        // Assert
        await save.ShouldThrowAsync<DbUpdateException>();
        var texts = Services.GetRequiredService<FakeLogCollector>().GetSnapshot().SelectMany(LogCapture.Texts);
        foreach (var text in texts)
        {
            text.ShouldNotContain(Sid);
            text.ShouldNotContain(Name);
        }
    }

    [Test]
    public async Task SaveChanges_StoresBoth_WhenSidExistsOnOtherDevice()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var first = await SaveDevice(familyId);
        var second = await SaveDevice(familyId);

        // Act
        await StoredAccounts.Save(Services, StoredAccounts.Create(first, Sid), StoredAccounts.Create(second, Sid));

        // Assert
        var firstRows = await StoredAccounts.List(Services, familyId, first.Id);
        var secondRows = await StoredAccounts.List(Services, familyId, second.Id);
        firstRows.ShouldHaveSingleItem();
        secondRows.ShouldHaveSingleItem();
    }

    private async Task<Device> SaveDevice(Guid familyId)
    {
        var device = RegisteredDevices.Create(familyId);
        await RegisteredDevices.Save(Services, device);
        return device;
    }
}
