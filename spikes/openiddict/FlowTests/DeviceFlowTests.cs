using System.Net;
using OpenIddictSpike.Server;

namespace OpenIddictSpike.FlowTests;

public sealed class DeviceFlowTests
{
    private SpikeFactory _factory = null!;

    [SetUp]
    public void CreateServer() => _factory = new SpikeFactory(PostgresFixture.NewDatabase());

    [TearDown]
    public async Task DisposeServer() => await _factory.DisposeAsync();

    [Test]
    public async Task DeviceAuthorization_IssuesShortUnambiguousUserCode()
    {
        // Arrange
        using var device = _factory.CreateClient();

        // Act
        var authorization = await Flows.StartDevice(device);

        // Assert
        authorization.UserCode.ShouldMatch("^[34679ACDEFGHJKMNPQRTUVWXY]{4}-[34679ACDEFGHJKMNPQRTUVWXY]{4}$");
        authorization.ExpiresIn.ShouldBeInRange(590, 600);
        authorization.VerificationUri.ShouldEndWith("/connect/verify");
        authorization.VerificationUriComplete.ShouldContain("user_code=");
    }

    [Test]
    public async Task DeviceCode_ReturnsAuthorizationPending_BeforeParentApproves()
    {
        // Arrange
        using var device = _factory.CreateClient();
        var authorization = await Flows.StartDevice(device);

        // Act
        var tokens = await Flows.PollDevice(device, authorization.DeviceCode);

        // Assert
        tokens.Error.ShouldBe("authorization_pending");
    }

    [Test]
    public async Task DeviceCode_IssuesDeviceTokens_WhenParentApprovesUserCode()
    {
        // Act
        var tokens = await Flows.PairDevice(_factory);

        // Assert
        tokens.Error.ShouldBeNull(tokens.ErrorDescription);
        tokens.AccessToken.ShouldNotBeNullOrEmpty();
        tokens.RefreshToken.ShouldNotBeNullOrEmpty();

        using var device = _factory.CreateClient();
        var me = await Flows.Me(device, tokens.AccessToken);
        me.Kind.ShouldBe("device");
        Guid.TryParse(me.Subject, out _).ShouldBeTrue("the device gets its own subject, not the parent's");
        me.FamilyId.ShouldBe(SpikeClients.SeededFamilyId.ToString());
        me.ClientId.ShouldBe(SpikeClients.WindowsDevice);
    }

    [Test]
    public async Task DeviceCode_ReturnsInvalidGrant_WhenRedeemedTwice()
    {
        // Arrange
        using var device = _factory.CreateClient();
        var authorization = await Flows.StartDevice(device);
        using var browser = _factory.CreateBrowser();
        await Flows.SignInParent(browser);
        using var approval = await Flows.SubmitUserCode(browser, authorization.UserCode);
        await Flows.PollDevice(device, authorization.DeviceCode);

        // Act
        var second = await Flows.PollDevice(device, authorization.DeviceCode);

        // Assert
        second.Error.ShouldBe("invalid_grant");
    }

    [Test]
    public async Task Verify_ShowsError_WhenUserCodeIsUnknown()
    {
        // Arrange
        using var browser = _factory.CreateBrowser();
        await Flows.SignInParent(browser);

        // Act
        using var response = await Flows.SubmitUserCode(browser, "AAAA-AAAA");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldContain("invalid or expired");
    }

    [Test]
    public async Task Verify_RedirectsToLogin_WhenParentIsNotSignedIn()
    {
        // Arrange
        using var browser = _factory.CreateBrowser();

        // Act
        using var response = await browser.GetAsync(new Uri("/connect/verify?user_code=AAAA-AAAA", UriKind.Relative));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.ShouldContain("/account/login?returnUrl=");
    }
}
