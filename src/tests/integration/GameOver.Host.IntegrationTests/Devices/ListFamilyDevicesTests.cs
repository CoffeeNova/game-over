using System.Net;
using System.Text.Json.Nodes;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity.Devices;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class ListFamilyDevicesTests
{
    private DeviceTokenTestHost _host = null!;

    [OneTimeSetUp]
    public async Task SetUp() => _host = await DeviceTokenTestHost.Create();

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task GetFamilyDevices_ReturnsDevicesOldestFirst_WhenParentIsMember()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var parent = await _host.CreateMemberParent(familyId);
        var first = await RegisteredDevices.Register(_host, familyId);
        var second = await RegisteredDevices.Register(_host, familyId);
        _host.ClearLogs();

        // Act
        var devices = await Read(familyId, parent.Token);

        // Assert
        Ids(devices).ShouldBe([first.DeviceId, second.DeviceId]);
        devices[0]!["name"]!.GetValue<string>().ShouldBe(RegisteredDevices.Name);
        _host.ShouldNotLogAny([RegisteredDevices.Name]);
    }

    [Test]
    public async Task GetFamilyDevices_ReturnsEmptyList_WhenFamilyHasNoDevices()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var parent = await _host.CreateMemberParent(familyId);

        // Act
        var devices = await Read(familyId, parent.Token);

        // Assert
        devices.ShouldBeEmpty();
    }

    [Test]
    public async Task GetFamilyDevices_ReturnsOnlyNamedFamily_WhenParentHasTwoFamilies()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        var otherFamilyId = Guid.NewGuid();
        var parent = await _host.CreateMemberParent(familyId);
        await FamilyMemberDatabase.Add(_host.Database.ConnectionString, otherFamilyId, parent.ParentId, Cancellation);
        var named = await RegisteredDevices.Register(_host, familyId);
        await RegisteredDevices.Register(_host, otherFamilyId);

        // Act
        var devices = await Read(familyId, parent.Token);

        // Assert
        Ids(devices).ShouldBe([named.DeviceId]);
    }

    [Test]
    public async Task GetFamilyDevices_ReturnsNotFound_WhenParentIsOfOtherFamily()
    {
        // Arrange
        var familyId = Guid.NewGuid();
        await RegisteredDevices.Register(_host, familyId);

        // Act
        var read = () => _host.AssertNotFoundForOtherFamilyParent(() => Request(familyId));

        // Assert
        await read();
    }

    [Test]
    public async Task GetFamilyDevices_ReturnsUnauthorized_WhenCallerIsDevice()
    {
        // Arrange
        var device = await RegisteredDevices.Register(_host, Guid.NewGuid());

        // Act
        using var response = await _host.Send(Request(device.FamilyId), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetFamilyDevices_ReturnsUnauthorized_WhenNoToken()
    {
        // Arrange
        using var request = Request(Guid.NewGuid());

        // Act
        using var response = await _host.Client.SendAsync(request, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetFamilyDevices_ReturnsForbidden_WhenParentHasNoAccount()
    {
        // Arrange
        var token = _host.Issuer.Issue(Guid.NewGuid().ToString());

        // Act
        using var response = await _host.Send(Request(Guid.NewGuid()), token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private static HttpRequestMessage Request(Guid familyId) => new(HttpMethod.Get, AccountApi.DevicesPath(familyId));

    private static IEnumerable<Guid> Ids(JsonArray devices) =>
        devices.Select(device => device!["id"]!.GetValue<Guid>());

    private async Task<JsonArray> Read(Guid familyId, string token)
    {
        using var response = await _host.Send(Request(familyId), token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await FamilyApi.Read<JsonArray>(response);
    }
}
