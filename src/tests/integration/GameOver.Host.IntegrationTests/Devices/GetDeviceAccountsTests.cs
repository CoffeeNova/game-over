using System.Net;
using System.Text.Json.Nodes;
using GameOver.Devices.Domain.Devices;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity.Devices;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class GetDeviceAccountsTests
{
    private DeviceTokenTestHost _host = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp() => _host = await DeviceTokenTestHost.Create();

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task GetDeviceAccounts_ReturnsPresentAccounts_WhenSomeAreRemoved()
    {
        // Arrange
        var device = await SaveDevice();
        var parent = await _host.CreateMemberParent(device.FamilyId);
        var childId = Guid.NewGuid();
        var unnamed = StoredAccounts.Create(device, "S-1-5-21-1-2-3-1001", name: null);
        var zoe = StoredAccounts.Create(device, "S-1-5-21-1-2-3-1002", "Zoe", isAdmin: true);
        var anna = StoredAccounts.Create(device, "S-1-5-21-1-2-3-1003", "Anna");
        var removed = StoredAccounts.Create(device, "S-1-5-21-1-2-3-1004", "Bob");
        anna.MapTo(childId);
        removed.MarkRemoved(DateTimeOffset.UtcNow);
        await StoredAccounts.Save(_host.Factory.Services, unnamed, zoe, anna, removed);

        // Act
        using var response = await _host.Send(Request(device.Id), parent.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        body.ShouldNotContain("sid", Case.Insensitive);
        body.ShouldNotContain("S-1-");
        var accounts = JsonNode.Parse(body)!.AsArray();
        accounts.Select(account => account!["id"]!.GetValue<Guid>()).ShouldBe([anna.Id, zoe.Id, unnamed.Id]);
        accounts[0]!["childId"]!.GetValue<Guid>().ShouldBe(childId);
        accounts[1]!["isAdmin"]!.GetValue<bool>().ShouldBeTrue();
        accounts[2]!["displayName"].ShouldBeNull();
    }

    [Test]
    public async Task GetDeviceAccounts_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var device = await SaveDevice();
        await StoredAccounts.Save(_host.Factory.Services, StoredAccounts.Create(device, "S-1-5-21-1-2-3-1001"));

        // Act / Assert
        await _host.AssertNotFoundForOtherFamilyParent(() => Request(device.Id));
    }

    [Test]
    public async Task GetDeviceAccounts_ReturnsUnauthorized_WhenCallerIsDevice()
    {
        // Arrange
        var device = await RegisteredDevices.Register(_host, Guid.NewGuid());

        // Act
        using var response = await _host.Send(Request(device.DeviceId), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetDeviceAccounts_ReturnsUnauthorized_WhenNoToken()
    {
        // Arrange
        using var request = Request(Guid.NewGuid());

        // Act
        using var response = await _host.Client.SendAsync(request, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetDeviceAccounts_ReturnsForbidden_WhenParentHasNoAccount()
    {
        // Arrange
        var token = _host.Issuer.Issue(Guid.NewGuid().ToString());

        // Act
        using var response = await _host.Send(Request(Guid.NewGuid()), token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static HttpRequestMessage Request(Guid deviceId) => new(HttpMethod.Get, AccountApi.AccountsPath(deviceId));

    private async Task<Device> SaveDevice()
    {
        var device = RegisteredDevices.Create(Guid.NewGuid());
        await RegisteredDevices.Save(_host.Factory.Services, device);
        return device;
    }
}
