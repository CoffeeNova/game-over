using System.Net;
using GameOver.Web.Host.IntegrationTests.Provider;
using GameOver.Web.Host.IntegrationTests.Sessions;
using GameOver.Web.Host.Sessions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.Web.Host.IntegrationTests.SignIn;

public sealed class SignOutTests
{
    private static readonly TimeSpan _expiring = TimeSpan.FromMinutes(4);

    private PanelTestHost _host;

    private const string UserPath = "/auth/user";

    [SetUp]
    public async Task StartHost() => _host = await PanelTestHost.Start();

    [TearDown]
    public async Task StopHost() => await _host.DisposeAsync();

    // The browser signs out with a cookie from before the last renewal, so the host must find the newest tokens.
    [Test]
    public async Task PostLogout_EndsSessionEverywhere_WhenSignedIn()
    {
        // Arrange
        var renewed = await _host.SignedInBrowser(_expiring);
        var browser = _host.NewBrowser(renewed.Cookies);
        using var renewal = await renewed.Get(UserPath);
        var newestIdToken = SessionTickets.Token(_host, renewed, "id_token");

        // Act
        using var response = await browser.SignOut();

        // Assert
        _host.Provider.Revocations.ShouldHaveSingleItem().ShouldBe(_host.Provider.NewestRefreshToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var location = response.Headers.Location.ShouldNotBeNull();
        location.GetLeftPart(UriPartial.Path).ShouldBe($"{_host.Provider.Address}/end_session");
        var query = QueryHelpers.ParseQuery(location.Query);
        query["id_token_hint"].ToString().ShouldBe(newestIdToken);
        query["post_logout_redirect_uri"].ToString().ShouldBe("https://panel.test/signout-callback-oidc");
        browser.Cookies.ShouldBeEmpty();
    }

    [Test]
    public async Task GetSignOutCallback_RedirectsToRoot_WhenProviderReturns()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        using var signOut = await browser.SignOut();
        var callback = await browser.FollowToProvider(signOut);

        // Act
        using var response = await browser.Navigate(callback);

        // Assert
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe("/");
    }

    // The host writes a renewed cookie when the answer starts, which can be long after the renewal.
    [Test]
    public async Task PostLogout_KeepsCookieDeleted_WhenForwardedRequestEndsLater()
    {
        // Arrange
        var browser = await _host.SignedInBrowser(_expiring);
        var signingOut = _host.NewBrowser(browser.Cookies);
        TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _host.Api.Respond = _ => hold.Task;
        var heldRequest = browser.Get("/api/v1/x");
        await WaitUntil(() => Task.FromResult(_host.Api.Requests.Count == 1));

        // Act
        using var signedOut = await signingOut.SignOut();
        hold.SetResult();
        using var held = await heldRequest;

        // Assert
        held.StatusCode.ShouldBe(HttpStatusCode.OK);
        PanelBrowser.SetCookies(held).ShouldBeEmpty();
    }

    [Test]
    public async Task PostLogout_BlocksCopiedCookie_WhenTokenIsStillFresh()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        var copy = _host.NewBrowser(browser.Cookies);

        // Act
        using var response = await browser.SignOut();

        // Assert
        using var user = await copy.Get(UserPath);
        user.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var api = await copy.Get("/api/v1/x");
        api.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        _host.Api.Requests.ShouldBeEmpty();
    }

    [Test]
    public async Task PostLogout_RevokesRotatedToken_WhenRenewalIsRunning()
    {
        // Arrange
        var browser = await _host.SignedInBrowser(_expiring);
        var signingOut = _host.NewBrowser(browser.Cookies);
        var (hold, heldRequest) = await StartHeldRenewal(browser);
        var signOut = signingOut.SignOut();
        await WaitUntil(() => IsEnded(browser));

        // Act
        hold.SetResult();
        using var held = await heldRequest;
        using var signedOut = await signOut;

        // Assert
        held.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        PanelBrowser.SetCookies(held).ShouldBeEmpty();
        var revoked = _host.Provider.Revocations.ShouldHaveSingleItem();
        revoked.ShouldBe(_host.Provider.NewestRefreshToken);
        revoked.ShouldNotBe(_host.Provider.Renewals.ShouldHaveSingleItem());
    }

    [Test]
    public async Task PostLogout_StartsNoRenewal_WhenTokenIsExpiring()
    {
        // Arrange
        var browser = await _host.SignedInBrowser(_expiring);

        // Act
        using var response = await browser.SignOut();

        // Assert
        _host.Provider.Renewals.ShouldBeEmpty();
        _host.Provider.Revocations.Count.ShouldBe(1);
    }

    [Test]
    public async Task PostLogout_DeletesEveryChunk_WhenCookieIsSplit()
    {
        // Arrange
        _host.Provider.TokenPadding = 4000;
        var browser = await _host.SignedInBrowser();
        browser.Cookies.Count.ShouldBeGreaterThan(3);
        using var before = await browser.Get(UserPath);
        before.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Act
        using var response = await browser.SignOut();

        // Assert
        browser.Cookies.ShouldBeEmpty();
    }

    [Test]
    public async Task PostLogout_StillSignsOut_WhenRevocationFails()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        _host.Provider.Failure = ProviderFailure.RefuseRevocation;

        // Act
        using var response = await browser.SignOut();

        // Assert
        response.Headers.Location.ShouldNotBeNull().AbsolutePath.ShouldBe("/end_session");
        browser.Cookies.ShouldBeEmpty();
        _host
            .Logs()
            .Where(record => record.Level == LogLevel.Warning && LogCapture.IsFrom(record, "GameOver."))
            .ShouldHaveSingleItem();
    }

    // The first host has the discovery document cached, so the sign-out goes to a second one.
    [Test]
    public async Task PostLogout_ReturnsToPanel_WhenDiscoveryIsUnavailable()
    {
        // Arrange
        var keys = new EphemeralDataProtectionProvider();
        await using var signInHost = await PanelTestHost.Start(keys: keys);
        await using var signOutHost = await PanelTestHost.Start(keys: keys);
        signOutHost.Provider.DiscoveryAvailable = false;
        var signedIn = await signInHost.SignedInBrowser();
        var browser = signOutHost.NewBrowser(signedIn.Cookies);

        // Act
        using var response = await browser.SignOut();

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe("/?signOut=incomplete");
        browser.Cookies.ShouldBeEmpty();
    }

    [Test]
    public async Task PostLogout_RedirectsToRoot_WhenThereIsNoSession()
    {
        // Act
        using var response = await _host.NewBrowser().SignOut();

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe("/");
    }

    [TestCase("https://evil.test")]
    [TestCase("null")]
    [TestCase(null)]
    public async Task PostLogout_ReturnsForbidden_WhenOriginIsNotPanel(string? origin)
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        var calls = _host.Provider.BackchannelCalls;

        // Act
        using var response = await browser.SignOut(origin);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        _host.Provider.BackchannelCalls.ShouldBe(calls);
        await browser.AssertSignedIn();
    }

    [TestCase("1")]
    [TestCase(null)]
    public async Task GetLogout_KeepsSession_WhenCalled(string? csrfHeader)
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/auth/logout");
        if (csrfHeader is not null)
            request.Headers.Add("X-CSRF", csrfHeader);

        // Act
        using var response = await browser.SendAsIs(request);

        // Assert
        await browser.AssertSignedIn();
    }

    [Test]
    public async Task PostLogout_LogsNoPersonalDataOrTokens_WhenSignedIn()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        var before = _host.NewBrowser(browser.Cookies);

        // Act
        using var response = await browser.SignOut();

        // Assert
        _host.AssertLogsArePrivate(before);
    }

    // Returns once the provider has the renewal, which waits until the source completes.
    private async Task<(TaskCompletionSource, Task<HttpResponseMessage>)> StartHeldRenewal(PanelBrowser browser)
    {
        TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _host.Provider.HoldRenewals = hold;
        var request = browser.Get(UserPath);
        await WaitUntil(() => Task.FromResult(_host.Provider.Renewals.Count == 1));
        return (hold, request);
    }

    // Asks with a fresh access token, so the question neither waits for a renewal nor starts one.
    private async Task<bool> IsEnded(PanelBrowser browser)
    {
        var ticket = SessionTickets.Read(_host, browser);
        var session = PanelSession.Read(ticket.Principal, ticket.Properties).ShouldNotBeNull();
        var fresh = session with { Tokens = session.Tokens with { ExpiresAt = DateTimeOffset.UtcNow.AddHours(1) } };
        var store = _host.Factory.Services.GetRequiredService<ISessionTokenStore>();
        var result = await store.GetCurrent(fresh, CancellationToken.None);
        return result.Value is SessionRefusedError;
    }

    private static async Task WaitUntil(Func<Task<bool>> condition)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await condition())
            await Task.Delay(TimeSpan.FromMilliseconds(10), limit.Token);
    }
}
