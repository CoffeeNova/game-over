using System.Net;
using System.Text.Json.Nodes;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity.Devices;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class GetDeviceAccountsTests
{
    private DeviceTokenTestHost _host = null!;

    [OneTimeSetUp]
    public async Task SetUp() => _host = await DeviceTokenTestHost.Create();

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task GetDeviceAccounts_ReturnsPresentAccounts_WhenSomeAreRemoved()
    {
        // Arrange
        var device = await RegisteredDevices.CreateAndSave(_host.Factory.Services, Guid.NewGuid());
        var parent = await _host.CreateMemberParent(device.FamilyId);
        var childId = Guid.NewGuid();
        var unnamed = StoredAccounts.Create(device, "S-1-5-21-1-2-3-1001", name: null);
        var zoe = StoredAccounts.Create(device, "S-1-5-21-1-2-3-1002", "PrivateName 816", isAdmin: true);
        var anna = StoredAccounts.Create(device, "S-1-5-21-1-2-3-1003", "PrivateName 815");
        var removed = StoredAccounts.Create(device, "S-1-5-21-1-2-3-1004", "Bob");
        anna.MapTo(childId);
        removed.MarkRemoved(DateTimeOffset.UtcNow);
        await StoredAccounts.Save(_host.Factory.Services, unnamed, zoe, anna, removed);
        _host.ClearLogs();

        // Act
        using var response = await _host.Send(Request(device.Id), parent.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        body.ShouldNotContain("sid");
        body.ShouldNotContain("S-1-");
        var accounts = JsonNode.Parse(body)!.AsArray();
        accounts.Select(account => account!["id"]!.GetValue<Guid>()).ShouldBe([anna.Id, zoe.Id, unnamed.Id]);
        accounts[0]!["childId"]!.GetValue<Guid>().ShouldBe(childId);
        accounts[1]!["isAdmin"]!.GetValue<bool>().ShouldBeTrue();
        accounts[2]!["displayName"].ShouldBeNull();
        _host.ShouldNotLogAny(["S-1-5-21-", "PrivateName 815", "PrivateName 816"]);
    }

    [Test]
    public async Task GetDeviceAccounts_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var device = await RegisteredDevices.CreateAndSave(_host.Factory.Services, Guid.NewGuid());
        await StoredAccounts.Save(_host.Factory.Services, StoredAccounts.Create(device, "S-1-5-21-1-2-3-1001"));

        // Act
        var read = () => _host.AssertNotFoundForOtherFamilyParent(() => Request(device.Id));

        // Assert
        await read();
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

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private static HttpRequestMessage Request(Guid deviceId) => new(HttpMethod.Get, AccountApi.AccountsPath(deviceId));
}
