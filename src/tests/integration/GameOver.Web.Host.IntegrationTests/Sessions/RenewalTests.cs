using System.Net;
using GameOver.Web.Host.IntegrationTests.Provider;
using Microsoft.AspNetCore.Authentication;

namespace GameOver.Web.Host.IntegrationTests.Sessions;

public sealed class RenewalTests
{
    private PanelTestHost _host;

    private const string UserPath = "/auth/user";

    [SetUp]
    public async Task StartHost() => _host = await PanelTestHost.Start();

    [TearDown]
    public async Task StopHost() => await _host.DisposeAsync();

    [Test]
    public async Task GetUser_RotatesTokens_WhenFourMinutesAreLeft()
    {
        // Arrange
        var browser = await SignIn(TimeSpan.FromMinutes(4));
        var before = SessionTickets.Read(_host, browser);

        // Act
        using var response = await browser.Get(UserPath);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        _host.Provider.Renewals.ShouldHaveSingleItem().ShouldBe(before.Properties.GetTokenValue("refresh_token"));
        var after = SessionTickets.Read(_host, browser);
        after.Properties.GetTokenValue("refresh_token").ShouldBe(_host.Provider.NewestRefreshToken);
        after.Principal.FindFirst("session_id")?.Value.ShouldBe(before.Principal.FindFirst("session_id")?.Value);
        PanelBrowser
            .SetCookies(response)
            .ShouldAllBe(cookie => cookie.Expires > DateTimeOffset.UtcNow.AddDays(14).AddMinutes(-1));
    }

    [Test]
    public async Task GetUser_KeepsCookie_WhenSixMinutesAreLeft()
    {
        // Arrange
        var browser = await SignIn(TimeSpan.FromMinutes(6));

        // Act
        using var response = await browser.Get(UserPath);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        _host.Provider.Renewals.ShouldBeEmpty();
        PanelBrowser.SetCookies(response).ShouldBeEmpty();
    }

    [Test]
    public async Task GetUser_KeepsSession_WhenRequestsAreParallel()
    {
        // Arrange
        var browser = await SignIn(TimeSpan.FromMinutes(4));
        var tabs = Enumerable.Range(0, 20).Select(_ => _host.NewBrowser(browser.Cookies)).ToList();

        // Act
        var responses = await Task.WhenAll(tabs.Select(tab => tab.Get(UserPath)));

        // Assert
        responses.ShouldAllBe(response => response.StatusCode == HttpStatusCode.OK);
        _host.Provider.Renewals.Count.ShouldBe(1);
        foreach (var response in responses)
            response.Dispose();
    }

    [Test]
    public async Task GetUser_KeepsSession_WhenOldCookieIsUsedAfterRenewal()
    {
        // Arrange
        var browser = await SignIn(TimeSpan.FromMinutes(4));
        var late = _host.NewBrowser(browser.Cookies);
        using var renewing = await browser.Get(UserPath);

        // Act
        using var response = await late.Get(UserPath);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        _host.Provider.Renewals.Count.ShouldBe(1);
        SessionTickets
            .Read(_host, late)
            .Properties.GetTokenValue("refresh_token")
            .ShouldBe(_host.Provider.NewestRefreshToken);
    }

    [TestCase(nameof(ProviderFailure.RefuseRenewal), HttpStatusCode.Unauthorized)]
    [TestCase(nameof(ProviderFailure.Unavailable), HttpStatusCode.ServiceUnavailable)]
    public async Task GetUser_ReturnsErrorAndKeepsCookie_WhenRenewalFailsAfterExpiry(
        string failure,
        HttpStatusCode expected
    )
    {
        // Arrange
        var browser = await SignIn(TimeSpan.FromSeconds(1));
        _host.Provider.Failure = Enum.Parse<ProviderFailure>(failure);
        await Task.Delay(TimeSpan.FromSeconds(1.2));

        // Act
        using var response = await browser.Get(UserPath);

        // Assert
        response.StatusCode.ShouldBe(expected);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        response.Headers.Location.ShouldBeNull();
        PanelBrowser.SetCookies(response).ShouldBeEmpty();
        _host.AssertLogsArePrivate(browser);
    }

    [Test]
    public async Task GetUser_ReturnsName_WhenRenewalFailsBeforeExpiry()
    {
        // Arrange
        var browser = await SignIn(TimeSpan.FromMinutes(4));
        _host.Provider.Failure = ProviderFailure.Unavailable;

        // Act
        using var response = await browser.Get(UserPath);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        PanelBrowser.SetCookies(response).ShouldBeEmpty();
    }

    [Test]
    public async Task GetUser_KeepsEachSession_WhenTwoParentsRenewInParallel()
    {
        // Arrange
        _host.Provider.GivenName = "Anna";
        var anna = await SignIn(TimeSpan.FromMinutes(4));
        _host.Provider.GivenName = "Boris";
        var boris = await SignIn(TimeSpan.FromMinutes(4));
        string[] subjects = [SubjectOf(anna), SubjectOf(boris)];

        // Act
        var names = await Task.WhenAll(ReadName(anna), ReadName(boris));

        // Assert
        names.ShouldBe(["""{"name":"Anna"}""", """{"name":"Boris"}"""]);
        _host.Provider.Renewals.Count.ShouldBe(2);
        subjects[0].ShouldNotBe(subjects[1]);
        new[] { SubjectOf(anna), SubjectOf(boris) }.ShouldBe(subjects);
        new[] { TokenSubjectOf(anna), TokenSubjectOf(boris) }.ShouldBe(subjects);
    }

    [Test]
    public async Task GetUser_ReturnsUnauthorized_WhenSessionIsIncomplete()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        var ticket = SessionTickets.Read(_host, browser);
        ticket.Properties.StoreTokens([]);
        var incomplete = _host.NewBrowser(SessionTickets.Cookie(_host, ticket));

        // Act
        using var response = await incomplete.Get(UserPath);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [TestCase("/")]
    [TestCase("/_framework/blazor.webassembly.js")]
    public async Task GetFile_CallsNoProvider_WhenSessionIsExpiring(string path)
    {
        // Arrange
        var browser = await SignIn(TimeSpan.FromMinutes(4));
        var calls = _host.Provider.BackchannelCalls;

        // Act
        using var response = await browser.Get(path);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        _host.Provider.BackchannelCalls.ShouldBe(calls);
    }

    [Test]
    public async Task GetUser_CallsNoProvider_WhenCsrfHeaderIsMissing()
    {
        // Arrange
        var browser = await SignIn(TimeSpan.FromMinutes(4));
        var calls = _host.Provider.BackchannelCalls;

        // Act
        using var response = await browser.Navigate(UserPath);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        _host.Provider.BackchannelCalls.ShouldBe(calls);
    }

    [Test]
    public async Task GetUser_LogsNoPersonalDataOrTokens_WhenTokensAreRenewed()
    {
        // Arrange
        var browser = await SignIn(TimeSpan.FromMinutes(4));

        // Act
        using var response = await browser.Get(UserPath);

        // Assert
        _host.Provider.Renewals.Count.ShouldBe(1);
        _host.AssertLogsArePrivate(browser);
    }

    // The provider's later access tokens live 15 minutes.
    private async Task<PanelBrowser> SignIn(TimeSpan accessTokenLifetime)
    {
        _host.Provider.AccessTokenLifetime = accessTokenLifetime;
        var browser = await _host.SignedInBrowser();
        _host.Provider.AccessTokenLifetime = TimeSpan.FromMinutes(15);
        return browser;
    }

    private static async Task<string> ReadName(PanelBrowser browser)
    {
        using var response = await browser.Get(UserPath);
        return await response.Content.ReadAsStringAsync();
    }

    private string SubjectOf(PanelBrowser browser) =>
        SessionTickets.Read(_host, browser).Principal.FindFirst("sub").ShouldNotBeNull().Value;

    private string TokenSubjectOf(PanelBrowser browser) =>
        _host.Provider.SubjectOf(
            SessionTickets.Read(_host, browser).Properties.GetTokenValue("access_token").ShouldNotBeNull()
        );
}
