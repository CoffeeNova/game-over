using System.Net;
using System.Text.Json.Nodes;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Host.IntegrationTests.Identity.Devices;

namespace GameOver.Host.IntegrationTests.Devices;

[TestFixture]
public sealed class CurrentDeviceTests
{
    private DeviceTokenTestHost _host = null!;

    private const string Me = "/api/v1/devices/me";
    private const string Client = "/api/v1/devices/me/client";

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _host = await DeviceTokenTestHost.Create();
        _host.Issuer.EmailVerified = true;
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task GetDevicesMe_ReturnsOwnDevice_WhenCallerIsDevice()
    {
        // Arrange
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var device = await RegisteredDevices.Register(_host, familyId);

        // Act
        using var response = await _host.Send(new HttpRequestMessage(HttpMethod.Get, Me), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await FamilyApi.Read<JsonObject>(response);
        body["id"]!.GetValue<Guid>().ShouldBe(device.DeviceId);
        body["name"]!.GetValue<string>().ShouldBe(RegisteredDevices.Name);
        body["platform"]!.GetValue<string>().ShouldBe("Windows");
        body["osVersion"]!.GetValue<string>().ShouldBe(RegisteredDevices.OsVersion);
        body["clientVersion"]!.GetValue<string>().ShouldBe(RegisteredDevices.ClientVersion);
        body["createdAt"].ShouldNotBeNull();
    }

    [Test]
    public async Task GetDevicesMe_ReturnsOnlyOwnDevice_WhenFamilyHasTwoDevices()
    {
        // Arrange
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var first = await RegisteredDevices.Register(_host, familyId);
        var second = await RegisteredDevices.Register(_host, familyId);

        // Act / Assert
        var firstId = await ReadDeviceId(first.Token);
        var secondId = await ReadDeviceId(second.Token);
        firstId.ShouldBe(first.DeviceId);
        secondId.ShouldBe(second.DeviceId);
    }

    [Test]
    public async Task GetDevicesMe_ReturnsNotFound_WhenDeviceRowIsMissing()
    {
        // Arrange
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var device = await _host.CreateDevice(familyId);

        // Act
        using var response = await _host.Send(new HttpRequestMessage(HttpMethod.Get, Me), device.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task GetDevicesMe_ReturnsUnauthorized_WhenCallerIsParent()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        await RegisteredDevices.Register(_host, familyId);

        // Act
        using var response = await _host.Send(new HttpRequestMessage(HttpMethod.Get, Me), owner.Token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetDevicesMe_ReturnsUnauthorized_WhenNoToken()
    {
        // Arrange / Act
        using var response = await _host.Client.GetAsync(Me, TestContext.CurrentContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetDevicesMe_ReturnsOnlyOwnDevice_WhenOtherFamilyHasDevice()
    {
        // Arrange
        var (_, firstFamily) = await FamilyApi.CreateFamily(_host);
        var (_, secondFamily) = await FamilyApi.CreateFamily(_host);
        var first = await RegisteredDevices.Register(_host, firstFamily);
        var second = await RegisteredDevices.Register(_host, secondFamily);

        // Act / Assert
        var firstId = await ReadDeviceId(first.Token);
        var secondId = await ReadDeviceId(second.Token);
        firstId.ShouldBe(first.DeviceId);
        secondId.ShouldBe(second.DeviceId);
    }

    [Test]
    public async Task PutDevicesMeClient_UpdatesValues_WhenRequestIsValid()
    {
        // Arrange
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var device = await RegisteredDevices.Register(_host, familyId);

        // Act
        using var response = await Report(device.Token, "Windows 11 Pro", "2.3.4");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var body = await ReadDevice(device.Token);
        body["osVersion"]!.GetValue<string>().ShouldBe("Windows 11 Pro");
        body["clientVersion"]!.GetValue<string>().ShouldBe("2.3.4");
    }

    [TestCase("Windows\u202E11")]
    [TestCase(" ")]
    [TestCase("Windows\n")]
    public async Task PutDevicesMeClient_ReturnsBadRequest_WhenOsVersionIsInvalid(string version)
    {
        // Arrange
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var device = await RegisteredDevices.Register(_host, familyId);

        // Act
        using var response = await Report(device.Token, version, "1.0");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task PutDevicesMeClient_DoesNotChangeOtherDevice_WhenSameFamily()
    {
        // Arrange
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var first = await RegisteredDevices.Register(_host, familyId);
        var second = await RegisteredDevices.Register(_host, familyId);

        // Act
        using var response = await Report(first.Token, "Windows 10", "9.0");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var body = await ReadDevice(second.Token);
        body["osVersion"]!.GetValue<string>().ShouldBe(RegisteredDevices.OsVersion);
        body["clientVersion"]!.GetValue<string>().ShouldBe(RegisteredDevices.ClientVersion);
    }

    [Test]
    public async Task PutDevicesMeClient_ReturnsUnauthorized_WhenCallerIsParent()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        await RegisteredDevices.Register(_host, familyId);

        // Act
        using var response = await Report(owner.Token, "Windows 11", "1.0");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PutDevicesMeClient_ReturnsNotFound_WhenDeviceRowIsMissing()
    {
        // Arrange
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var device = await _host.CreateDevice(familyId);

        // Act
        using var response = await Report(device.Token, "Windows 11", "1.0");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task PutDevicesMeClient_ReturnsTooManyRequests_WhenDeviceExceedsLimit()
    {
        // Arrange
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var first = await RegisteredDevices.Register(_host, familyId);
        var second = await RegisteredDevices.Register(_host, familyId);
        await UseQuota(first.Token);

        // Act
        using var rejected = await Report(first.Token, "Windows 11", "1.0");
        using var other = await Report(second.Token, "Windows 11", "1.0");

        // Assert
        rejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        rejected.Headers.RetryAfter.ShouldNotBeNull();
        other.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task PutDevicesMeClient_DoesNotUseQuota_WhenRequestIsUnauthorized()
    {
        // Arrange
        var (owner, familyId) = await FamilyApi.CreateFamily(_host);
        var device = await RegisteredDevices.Register(_host, familyId);
        for (var i = 0; i < 7; i++)
        {
            using var unauthorized = await Report(owner.Token, "Windows 11", "1.0");
            unauthorized.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            using var invalid = await Report("invalid-token", "Windows 11", "1.0");
            invalid.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        await UseQuota(device.Token);

        // Act
        using var rejected = await Report(device.Token, "Windows 11", "1.0");

        // Assert
        rejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Test]
    public async Task PutDevicesMeClient_LogsOnlyDeviceId_WhenRequestIsValid()
    {
        // Arrange
        var (_, familyId) = await FamilyApi.CreateFamily(_host);
        var device = await RegisteredDevices.Register(_host, familyId);
        const string Os = "PrivateOS 472";
        const string ClientVersion = "PrivateClient 293";
        _host.ClearLogs();

        // Act
        using var response = await Report(device.Token, Os, ClientVersion);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _host.ShouldNotLogAny([Os, ClientVersion]);
        _host.LogTexts().ShouldContain(text => text.Contains(device.DeviceId.ToString(), StringComparison.Ordinal));
    }

    private async Task UseQuota(string token)
    {
        for (var i = 0; i < 6; i++)
        {
            using var accepted = await Report(token, "Windows 11", "1.0");
            accepted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
    }

    private Task<HttpResponseMessage> Report(string token, string os, string version) =>
        _host.Send(
            new HttpRequestMessage(HttpMethod.Put, Client)
            {
                Content = JsonContent.Create(new { osVersion = os, clientVersion = version }),
            },
            token
        );

    private async Task<Guid> ReadDeviceId(string token)
    {
        var body = await ReadDevice(token);
        return body["id"]!.GetValue<Guid>();
    }

    private async Task<JsonObject> ReadDevice(string token)
    {
        using var response = await _host.Send(new HttpRequestMessage(HttpMethod.Get, Me), token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await FamilyApi.Read<JsonObject>(response);
    }
}
