using System.Net;

namespace GameOver.Web.Host.IntegrationTests.SignIn;

public sealed class UserEndpointTests
{
    private const string UserPath = "/auth/user";

    private PanelTestHost _host;

    [OneTimeSetUp]
    public async Task StartHost() => _host = await PanelTestHost.Start();

    [OneTimeTearDown]
    public async Task StopHost() => await _host.DisposeAsync();

    [Test]
    public async Task GetUser_ReturnsOnlyName_WhenSignedIn()
    {
        // Arrange
        _host.Provider.GivenName = "Anna";
        var browser = await _host.SignedInBrowser();

        // Act
        using var response = await browser.Get(UserPath);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldBe("""{"name":"Anna"}""");
    }

    [Test]
    public async Task GetUser_ReturnsNullName_WhenProviderSendsNone()
    {
        // Arrange
        _host.Provider.GivenName = null;
        var browser = await _host.SignedInBrowser();

        // Act
        using var response = await browser.Get(UserPath);

        // Assert
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldBe("""{"name":null}""");
    }

    [Test]
    public async Task GetUser_ReturnsUnauthorized_WhenThereIsNoSession()
    {
        // Act
        using var response = await _host.NewBrowser().Get(UserPath);

        // Assert
        AssertUnauthorized(response);
    }

    [Test]
    public async Task GetUser_ReturnsUnauthorized_WhenCookieIsChanged()
    {
        // Arrange
        var signedIn = await _host.SignedInBrowser();
        var changed = signedIn.Cookies.ToDictionary(cookie => cookie.Key, cookie => $"A{cookie.Value}");
        var browser = _host.NewBrowser(changed);

        // Act
        using var response = await browser.Get(UserPath);

        // Assert
        AssertUnauthorized(response);
    }

    [Test]
    public async Task GetUser_ReturnsUnauthorized_WhenCookieCannotBeDecrypted()
    {
        // Arrange
        await using var otherHost = await PanelTestHost.Start();
        var otherBrowser = await otherHost.SignedInBrowser();
        var browser = _host.NewBrowser(otherBrowser.Cookies);

        // Act
        using var response = await browser.Get(UserPath);

        // Assert
        AssertUnauthorized(response);
    }

    private static void AssertUnauthorized(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        response.Headers.Location.ShouldBeNull();
    }
}
