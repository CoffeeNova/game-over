using System.Net;
using GameOver.Web.Host.IntegrationTests.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace GameOver.Web.Host.IntegrationTests.SignIn;

public sealed class SignInTests
{
    private PanelTestHost _host;

    [SetUp]
    public async Task StartHost() => _host = await PanelTestHost.Start();

    [TearDown]
    public async Task StopHost() => await _host.DisposeAsync();

    [Test]
    public async Task GetLogin_RedirectsToProvider_WhenHostHeaderIsForged()
    {
        // Arrange
        using var request = new HttpRequestMessage(HttpMethod.Get, "/auth/login");
        request.Headers.Host = "evil.test";

        // Act
        using var response = await _host.NewBrowser().SendAsIs(request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var location = response.Headers.Location.ShouldNotBeNull();
        location.GetLeftPart(UriPartial.Path).ShouldBe($"{_host.Provider.Address}/authorize");
        var query = QueryHelpers.ParseQuery(location.Query);
        query["response_type"].ToString().ShouldBe("code");
        query["code_challenge_method"].ToString().ShouldBe("S256");
        query["code_challenge"].ToString().ShouldNotBeEmpty();
        query.ShouldNotContainKey("response_mode");
        query["redirect_uri"].ToString().ShouldBe("https://panel.test/signin-oidc");
        string[] scopes = ["openid", "profile", "email", "offline_access", PanelTestHost.AudienceScope];
        query["scope"].ToString().Split(' ').ShouldBe(scopes, ignoreOrder: true);
    }

    [Test]
    public async Task GetSignInCallback_CreatesSession_WhenProviderAccepts()
    {
        // Arrange
        var browser = _host.NewBrowser();
        var callback = await browser.StartSignIn("/family");

        // Act
        using var response = await browser.Navigate(callback);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe("/family");
        var cookies = PanelBrowser
            .SetCookies(response)
            .Where(cookie => cookie.Expires > DateTimeOffset.UtcNow)
            .ToList();
        cookies.ShouldNotBeEmpty();
        foreach (var cookie in cookies)
            AssertSessionCookie(cookie);
    }

    [Test]
    public async Task GetSignInCallback_StoresOnlyNeededClaims_WhenProviderSendsMore()
    {
        // Act
        var browser = await _host.SignedInBrowser();

        // Assert
        var ticket = SessionTickets.Read(_host, browser);
        ticket
            .Principal.Claims.Select(claim => claim.Type)
            .ShouldBe(["sub", "given_name", "session_id"], ignoreOrder: true);
        ticket
            .Properties.GetTokens()
            .Select(token => token.Name)
            .ShouldBe(["access_token", "refresh_token", "id_token", "expires_at"], ignoreOrder: true);
    }

    [Test]
    public async Task GetLogin_ReturnsToAddress_WhenItHasQueryAndNonAsciiCharacters()
    {
        // Act
        using var response = await _host.NewBrowser().SignIn("/family?name=Аня&x=1");

        // Assert
        var location = response.Headers.Location.ShouldNotBeNull().OriginalString;
        location.ShouldBe("/family?name=%D0%90%D0%BD%D1%8F&x=1");
    }

    [Test]
    public async Task GetSignInCallback_KeepsSession_WhenCallbackIsRepeated()
    {
        // Arrange
        var browser = _host.NewBrowser();
        var callback = await browser.StartSignIn();
        using var first = await browser.Navigate(callback);

        // Act
        using var repeated = await browser.Navigate(callback);

        // Assert
        repeated.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe("/?signIn=failed");
        await AssertSignedIn(browser);
    }

    [Test]
    public async Task SignIn_LogsNoPersonalDataOrTokens_WhenItSucceeds()
    {
        // Act
        var browser = await _host.SignedInBrowser();

        // Assert
        _host.AssertLogsArePrivate(browser);
    }

    // A rule for one log provider wins over a general one, so the limits must hold for it too.
    [Test]
    public async Task SignIn_LogsNoPersonalDataOrTokens_WhenOneLogProviderIsSetToTrace()
    {
        // Arrange
        Dictionary<string, string?> settings = new() { ["Logging:Fake:LogLevel:Default"] = "Trace" };
        await using var host = await PanelTestHost.Start(settings);

        // Act
        var browser = await host.SignedInBrowser();

        // Assert
        host.AssertLogsArePrivate(browser);
    }

    // Strict cookies would be missing when the provider sends the browser back.
    [Test]
    public async Task GetLogin_SetsLaxCookies_WhenSignInStarts()
    {
        // Act
        using var response = await _host.NewBrowser().Navigate("/auth/login");

        // Assert
        var cookies = PanelBrowser.SetCookies(response);
        cookies.Count.ShouldBe(2);
        cookies.ShouldAllBe(cookie => cookie.SameSite == SameSiteMode.Lax && cookie.Secure && cookie.HttpOnly);
    }

    // The handler's own address for a sign-out started by the provider; any site could open it.
    [Test]
    public async Task GetRemoteSignOut_KeepsSession_WhenAnotherSiteOpensIt()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();

        // Act
        using var response = await browser.Navigate("/signout-oidc");

        // Assert
        PanelBrowser.SetCookies(response).ShouldBeEmpty();
        await AssertSignedIn(browser);
    }

    private static async Task AssertSignedIn(PanelBrowser browser)
    {
        using var user = await browser.Get("/auth/user");
        user.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static void AssertSessionCookie(SetCookieHeaderValue cookie)
    {
        cookie.Name.ToString().ShouldStartWith(PanelTestHost.SessionCookie);
        cookie.Secure.ShouldBeTrue();
        cookie.HttpOnly.ShouldBeTrue();
        cookie.SameSite.ShouldBe(SameSiteMode.Strict);
        cookie.Path.ToString().ShouldBe("/");
        cookie.Domain.HasValue.ShouldBeFalse();
        cookie.Expires.ShouldNotBeNull().ShouldBe(DateTimeOffset.UtcNow.AddDays(14), TimeSpan.FromMinutes(1));
    }
}
