using GameOver.Devices.Contracts.Accounts;
using GameOver.Devices.Domain.Devices;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class ChildDevicesTests
{
    private GameOverFactory? _factory;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var database = await MigratedDatabase.Create();
        _factory = new GameOverFactory(database.ConnectionString);
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        if (_factory is not null)
            await _factory.DisposeAsync();
    }

    [Test]
    public async Task List_ReturnsDistinctDevices_WhenChildHasAccounts()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var expected = await LinkPcs(familyId, childId);

        // Act
        var devices = await List(familyId, childId);

        // Assert
        devices.ShouldBe(expected);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private IServiceProvider Services => _factory.ShouldNotBeNull().Services;

    // Returns the PCs that belong to the child, among PCs of a sibling and of another family.
    private async Task<IEnumerable<Guid>> LinkPcs(Guid familyId, Guid childId)
    {
        var laptop = await RegisteredDevices.CreateAndSave(Services, familyId);
        var desktop = await RegisteredDevices.CreateAndSave(Services, familyId);
        var siblings = await RegisteredDevices.CreateAndSave(Services, familyId);
        var foreign = await RegisteredDevices.CreateAndSave(Services, Guid.NewGuid());
        await Save(laptop, "S-1-5-21-1-2-3-1001", childId);
        await Save(laptop, "S-1-5-21-1-2-3-1002", childId);
        await Save(desktop, "S-1-5-21-1-2-3-1003", childId, removedAt: DateTimeOffset.UtcNow);
        await Save(siblings, "S-1-5-21-1-2-3-1004", Guid.NewGuid());
        await Save(foreign, "S-1-5-21-1-2-3-1005", childId);
        return new[] { laptop.Id, desktop.Id }.Order();
    }

    private async Task Save(Device device, string sid, Guid childId, DateTimeOffset? removedAt = null)
    {
        var account = StoredAccounts.Create(device, sid);
        account.MapTo(childId);
        if (removedAt is { } time)
            account.MarkRemoved(time);
        await StoredAccounts.Save(Services, account);
    }

    private async Task<IReadOnlyList<Guid>> List(Guid familyId, Guid childId)
    {
        await using var scope = FamilyScopes.CreateForParent(Services, familyId);
        var devices = scope.ServiceProvider.GetRequiredService<IChildDevices>();
        return await devices.List(familyId, childId, Cancellation);
    }
}
