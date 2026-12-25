using System.Net;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Devices;
using GameOver.Host.IntegrationTests.Migrations;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class ChildRemovalTests
{
    private DeviceTokenTestHost _host = null!;
    private const string Name = "PrivateName 815";

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _host = await DeviceTokenTestHost.Create();
        _host.Issuer.EmailVerified = true;
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task DeleteChild_UnmapsOnlyItsAccounts_WhenFamilyHasOtherMappings()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var childId = await CreateChild(owner, familyId);
        var siblingId = await CreateChild(owner, familyId);
        var laptop = await RegisteredDevices.CreateAndSave(_host.Factory.Services, familyId);
        var desktop = await RegisteredDevices.CreateAndSave(_host.Factory.Services, familyId);
        var present = Mapped(laptop, "S-1-5-21-1-2-3-1001", childId);
        var removed = Mapped(desktop, "S-1-5-21-1-2-3-1002", childId);
        removed.MarkRemoved(DateTimeOffset.UtcNow);
        var sibling = Mapped(desktop, "S-1-5-21-1-2-3-1003", siblingId);
        await StoredAccounts.Save(_host.Factory.Services, present, removed, sibling);
        _host.ClearLogs();

        // Act
        using var response = await DeleteChild(owner, familyId, childId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var onLaptop = await StoredAccounts.List(_host.Factory.Services, familyId, laptop.Id);
        var onDesktop = await StoredAccounts.List(_host.Factory.Services, familyId, desktop.Id);
        onLaptop.ShouldHaveSingleItem().ChildId.ShouldBeNull();
        onDesktop.Single(account => account.Id == removed.Id).ChildId.ShouldBeNull();
        onDesktop.Single(account => account.Id == sibling.Id).ChildId.ShouldBe(siblingId);
        var undelivered = await StoredOutbox.Count(_host.Database.ConnectionString, "families", familyId);
        undelivered.ShouldBe(0);
        _host.ShouldNotLogAny(["S-1-5-21-", Name]);
    }

    [Test]
    public async Task DeleteChild_UnmapsPresentAccount_WhenLockHolderDeletesAnotherOfItsAccounts()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var childId = await CreateChild(owner, familyId);
        var laptop = await RegisteredDevices.CreateAndSave(_host.Factory.Services, familyId);
        var present = Mapped(laptop, "S-1-5-21-1-2-3-1001", childId);
        var removed = Mapped(laptop, "S-1-5-21-1-2-3-1002", childId);
        removed.MarkRemoved(DateTimeOffset.UtcNow);
        await StoredAccounts.Save(_host.Factory.Services, present, removed);

        // Act
        using var response = await DeleteChildDuringReport(owner, familyId, childId, removed);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var rows = await StoredAccounts.List(_host.Factory.Services, familyId, laptop.Id);
        rows.ShouldHaveSingleItem().ChildId.ShouldBeNull();
    }

    // Deletes the account under the lock of its device, as a report does, once the child removal waits for that lock.
    private async Task<HttpResponseMessage> DeleteChildDuringReport(
        TestParent owner,
        Guid familyId,
        Guid childId,
        DeviceAccount account
    )
    {
        await using var report = await StoredAccounts.Lock(_host.Factory.Services, familyId, account.DeviceId);
        var deletion = DeleteChild(owner, familyId, childId);
        await DatabaseInspector.WaitUntilBlocked(_host.Database.ConnectionString, 1, Cancellation);
        await StoredAccounts.Delete(report, account);
        return await deletion;
    }

    private Task<HttpResponseMessage> DeleteChild(TestParent owner, Guid familyId, Guid childId)
    {
        var path = $"{FamilyApi.FamiliesPath}/{familyId}/children/{childId}";
        return _host.Send(new HttpRequestMessage(HttpMethod.Delete, path), owner.Token);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private static DeviceAccount Mapped(Device device, string sid, Guid childId)
    {
        var account = StoredAccounts.Create(device, sid, Name);
        account.MapTo(childId);
        return account;
    }

    private async Task<Guid> CreateChild(TestParent parent, Guid familyId)
    {
        var child = await FamilyApi.CreateChild(_host, parent, familyId);
        return child.Id;
    }
}
