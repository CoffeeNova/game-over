using System.Net;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Identity.Devices;
using GameOver.Shared.Contracts.Families;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class ChildRemovalTests
{
    private const string Name = "PrivateName 815";
    private DeviceTokenTestHost _host = null!;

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
        var childId = await AddChild(owner, familyId);
        var siblingId = await AddChild(owner, familyId);
        var laptop = await SaveDevice(familyId);
        var desktop = await SaveDevice(familyId);
        var present = Mapped(laptop, "S-1-5-21-1-2-3-1001", childId);
        var removed = Mapped(desktop, "S-1-5-21-1-2-3-1002", childId);
        removed.MarkRemoved(DateTimeOffset.UtcNow);
        var sibling = Mapped(desktop, "S-1-5-21-1-2-3-1003", siblingId);
        await StoredAccounts.Save(_host.Factory.Services, present, removed, sibling);
        _host.ClearLogs();

        // Act
        var request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"{FamilyApi.FamiliesPath}/{familyId}/children/{childId}"
        );
        using var response = await _host.Send(request, owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var onLaptop = await StoredAccounts.List(_host.Factory.Services, familyId, laptop.Id);
        var onDesktop = await StoredAccounts.List(_host.Factory.Services, familyId, desktop.Id);
        onLaptop.ShouldHaveSingleItem().ChildId.ShouldBeNull();
        onDesktop.Single(account => account.Id == removed.Id).ChildId.ShouldBeNull();
        onDesktop.Single(account => account.Id == sibling.Id).ChildId.ShouldBe(siblingId);
        _host.ShouldNotLogAny(["S-1-5-21-", Name]);
    }

    private static DeviceAccount Mapped(Device device, string sid, Guid childId)
    {
        var account = StoredAccounts.Create(device, sid, Name);
        account.MapTo(childId);
        return account;
    }

    private async Task<Guid> AddChild(TestParent parent, Guid familyId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{FamilyApi.FamiliesPath}/{familyId}/children")
        {
            Content = JsonContent.Create(new ChildProfileRequest("Anna", "fox")),
        };
        using var response = await _host.Send(request, parent.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var child = await FamilyApi.Read<ChildProfileResponse>(response);
        return child.Id;
    }

    private async Task<Device> SaveDevice(Guid familyId)
    {
        var device = RegisteredDevices.Create(familyId);
        await RegisteredDevices.Save(_host.Factory.Services, device);
        return device;
    }
}
