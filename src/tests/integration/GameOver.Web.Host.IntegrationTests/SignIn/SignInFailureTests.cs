using System.Net;
using GameOver.Web.Host.IntegrationTests.Provider;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Web.Host.IntegrationTests.SignIn;

public sealed class SignInFailureTests
{
    private PanelTestHost _host;
    private PanelBrowser _browser;

    [SetUp]
    public async Task StartHost()
    {
        _host = await PanelTestHost.Start();
        _browser = _host.NewBrowser();
    }

    [TearDown]
    public async Task StopHost()
    {
        _browser.Dispose();
        await _host.DisposeAsync();
    }

    [TestCase(nameof(ProviderFailure.RefuseAuthorization))]
    [TestCase(nameof(ProviderFailure.Unavailable))]
    [TestCase(nameof(ProviderFailure.NoRefreshToken))]
    public async Task SignIn_CreatesNoSession_WhenProviderFails(string failure)
    {
        // Arrange
        _host.Provider.Failure = Enum.Parse<ProviderFailure>(failure);

        // Act
        using var response = await _browser.SignIn("/family");

        // Assert
        await AssertFailed(response);
    }

    [Test]
    public async Task GetSignInCallback_CreatesNoSession_WhenStateIsChanged()
    {
        // Arrange
        var callback = await _browser.StartSignIn();
        var changed = callback.Replace("state=", "state=x", StringComparison.Ordinal);

        // Act
        using var response = await _browser.Navigate(changed);

        // Assert
        await AssertFailed(response);
    }

    [Test]
    public async Task GetSignInCallback_CreatesNoSession_WhenParametersAreMissing()
    {
        // Act
        using var response = await _browser.Navigate("/signin-oidc");

        // Assert
        await AssertFailed(response);
    }

    [Test]
    public async Task GetLogin_ReturnsToPanel_WhenDiscoveryIsUnavailable()
    {
        // Arrange
        _host.Provider.DiscoveryAvailable = false;

        // Act
        using var response = await _browser.Navigate("/auth/login");

        // Assert
        await AssertFailed(response);
    }

    [Test]
    public async Task SignIn_LogsError_WhenProviderReturnsNoRefreshToken()
    {
        // Arrange
        _host.Provider.Failure = ProviderFailure.NoRefreshToken;

        // Act
        using var response = await _browser.SignIn();

        // Assert
        OwnRecords(LogLevel.Error).ShouldHaveSingleItem();
        _host.AssertLogsArePrivate(_browser);
    }

    [Test]
    public async Task SignIn_LogsOnlyErrorCode_WhenProviderRefuses()
    {
        // Arrange
        _host.Provider.Failure = ProviderFailure.RefuseAuthorization;

        // Act
        using var response = await _browser.SignIn();

        // Assert
        var warning = OwnRecords(LogLevel.Warning).ShouldHaveSingleItem();
        warning.GetStructuredStateValue("FailureKind").ShouldBe("RefusedByProvider");
        warning.GetStructuredStateValue("ErrorCode").ShouldBe("access_denied");
        _host.AssertLogsArePrivate(_browser);
    }

    [Test]
    public async Task GetSignInCallback_LogsNoFreeText_WhenErrorIsNotACode()
    {
        // Arrange
        var callback = await _browser.StartSignIn();
        var error = Uri.EscapeDataString("Anna Smith, anna@parents.test");

        // Act
        using var response = await _browser.Navigate($"{callback}&error={error}");

        // Assert
        await AssertFailed(response);
        OwnRecords(LogLevel.Warning).ShouldHaveSingleItem();
        _host.Logs().SelectMany(LogCapture.Texts).Where(text => text.Contains("Anna Smith")).ShouldBeEmpty();
    }

    private async Task AssertFailed(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe("/?signIn=failed");
        using var user = await _browser.Get("/auth/user");
        user.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private IEnumerable<FakeLogRecord> OwnRecords(LogLevel level) =>
        _host.Logs().Where(record => record.Level == level && LogCapture.IsFrom(record, "GameOver."));
}
