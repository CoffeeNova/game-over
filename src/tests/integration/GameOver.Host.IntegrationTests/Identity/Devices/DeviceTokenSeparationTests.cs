using System.Net;

namespace GameOver.Host.IntegrationTests.Identity.Devices;

public sealed class DeviceTokenSeparationTests
{
    private const string Parents = "/api/v1/parents";
    private const string ParentAccountRequired = "parent-account-required";

    private Guid _deviceId;
    private Guid _familyId;
    private string _parentSubject = null!;
    private DeviceTokenTestHost _host = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp() => _host = await DeviceTokenTestHost.Create();

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _host.DisposeAsync();

    [SetUp]
    public void SetUp()
    {
        _deviceId = Guid.NewGuid();
        _familyId = Guid.NewGuid();
        _parentSubject = Guid.NewGuid().ToString();
    }

    [Test]
    public async Task DeviceOnly_Returns401_WhenParentTokenWithAccountIsUsed()
    {
        // Arrange
        await CreateParentAccount();

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [TestCase("GET", Parents + "/me")]
    [TestCase("POST", Parents)]
    [TestCase("GET", TokenTestHost.ParentOnly)]
    public async Task ParentEndpoints_Return401_WhenDeviceTokenIsUsed(string method, string path)
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        _host.UseToken(_host.Issuer.IssueDevice(DeviceSubject, _familyId));

        // Act
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        using var response = await _host.Client.SendAsync(request, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task ParentAndDevice_Returns403_WhenDeviceTokenIsAlone()
    {
        // Arrange
        await _host.Pair(_deviceId, _familyId);
        _host.UseToken(_host.Issuer.IssueDevice(DeviceSubject, _familyId));

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.ParentAndDevice, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await ShouldNotBeParentAccountRequired(response);
    }

    [Test]
    public async Task ParentAndDevice_Returns403_WhenParentTokenIsAlone()
    {
        // Arrange
        await CreateParentAccount();

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.ParentAndDevice, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await ShouldNotBeParentAccountRequired(response);
    }

    [TestCase("gameover_device_id")]
    [TestCase("GAMEOVER_DEVICE_ID")]
    [TestCase("gameover_device_family_id")]
    public async Task DeviceOnly_Returns401_WhenParentTokenForgesDeviceClaims(string claimType)
    {
        // Arrange
        _host.UseToken(
            _host.Issuer.Issue(_parentSubject, shape => shape.Claims[claimType] = Guid.NewGuid().ToString())
        );

        // Act
        using var response = await _host.Client.GetAsync(DeviceTokenTestHost.DeviceOnly, Cancellation);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private string DeviceSubject => FakeMachineIdentityProvider.Subject(_deviceId);

    private async Task CreateParentAccount()
    {
        _host.UseToken(_host.Issuer.Issue(_parentSubject));
        using var created = await _host.Client.PostAsync(Parents, null, Cancellation);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    private static async Task ShouldNotBeParentAccountRequired(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(Cancellation);
        text.ShouldNotContain(ParentAccountRequired);
    }
}
