using System.Net;
using System.Text;
using GameOver.Web.Host.IntegrationTests.Provider;
using GameOver.Web.Host.IntegrationTests.Sessions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Web.Host.IntegrationTests.Forwarding;

public sealed class ApiForwardingTests
{
    private PanelTestHost _host;
    private FakeTimeProvider _clock;

    private const string ApiPath = "/api/v1/families";
    private const string ProblemJson = "application/problem+json";

    [SetUp]
    public async Task StartHost()
    {
        _clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        _host = await PanelTestHost.Start(clock: _clock);
    }

    [TearDown]
    public async Task StopHost() => await _host.DisposeAsync();

    [Test]
    public async Task SendApi_ForwardsRequest_WhenSignedIn()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{ApiPath}?x=1&y=%20a");
        request.Content = new StringContent("""{"name":"Home"}""", Encoding.UTF8, "application/json");

        // Act
        using var response = await browser.Send(request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var received = _host.Api.Requests.ShouldHaveSingleItem();
        received.Method.ShouldBe("POST");
        received.PathAndQuery.ShouldBe($"{ApiPath}?x=1&y=%20a");
        received.Body.ShouldBe("""{"name":"Home"}""");
        received.Header("Content-Type").ShouldStartWith("application/json");
        received.Header("Authorization").ShouldBe($"Bearer {SessionTickets.Token(_host, browser, "access_token")}");
        received.Header("Host").ShouldBe(new Uri(_host.Api.Address).Authority);
        received.Headers.ShouldNotContainKey("Cookie");
        received.Headers.ShouldNotContainKey("X-CSRF");
    }

    [Test]
    public async Task SendApi_ReplacesClientHeaders_WhenBrowserSendsThem()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        using var request = ForgedRequest();

        // Act
        using var response = await browser.Send(request);

        // Assert
        var received = _host.Api.Requests.ShouldHaveSingleItem();
        received.Headers.Values.ShouldNotContain(value => value.ToString().Contains("evil.test"));
        received.Header("Authorization").ShouldBe($"Bearer {SessionTickets.Token(_host, browser, "access_token")}");
        received.Header("X-Forwarded-For").ShouldBeOneOf("127.0.0.1", "::1");
    }

    [Test]
    public async Task GetApi_PassesResponseThrough_WhenApiAnswersUnauthorized()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        _host.Api.Respond = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers.WWWAuthenticate = "Bearer error=\"stub\"";
            return context.Response.WriteAsync("from the API");
        };

        // Act
        using var response = await browser.Get(ApiPath);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().ShouldBe("Bearer error=\"stub\"");
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldBe("from the API");
        using var user = await browser.Get("/auth/user");
        user.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task GetApi_PassesResponseThrough_WhenApiRedirects()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        _host.Api.Respond = context =>
        {
            context.Response.Redirect("/api/v1/other");
            return Task.CompletedTask;
        };

        // Act
        using var response = await browser.Get(ApiPath);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe("/api/v1/other");
        _host.Api.Requests.Count.ShouldBe(1);
    }

    [Test]
    public async Task GetApi_UsesRenewedToken_WhenTokenIsExpiring()
    {
        // Arrange
        var browser = await _host.SignedInBrowser(TimeSpan.FromMinutes(4));
        var oldToken = SessionTickets.Token(_host, browser, "access_token");

        // Act
        using var response = await browser.Get(ApiPath);

        // Assert
        var newToken = SessionTickets.Token(_host, browser, "access_token");
        newToken.ShouldNotBe(oldToken);
        _host.Api.Requests.ShouldHaveSingleItem().Header("Authorization").ShouldBe($"Bearer {newToken}");
    }

    [Test]
    public async Task GetApi_SendsOwnToken_WhenTwoParentsRenewInParallel()
    {
        // Arrange
        var first = await _host.SignedInBrowser(TimeSpan.FromMinutes(4));
        var second = await _host.SignedInBrowser(TimeSpan.FromMinutes(4));

        // Act
        var responses = await Task.WhenAll(first.Get("/api/first"), second.Get("/api/second"));

        // Assert
        foreach (var response in responses)
            response.Dispose();

        _host.Provider.Renewals.Count.ShouldBe(2);
        SubjectAtApi("/api/first").ShouldBe(SessionTickets.Subject(_host, first));
        SubjectAtApi("/api/second").ShouldBe(SessionTickets.Subject(_host, second));
        SessionTickets.Subject(_host, first).ShouldNotBe(SessionTickets.Subject(_host, second));
    }

    [TestCase("/api/v1/x")]
    [TestCase("/hubs/x")]
    public async Task GetApi_ReturnsUnauthorized_WhenThereIsNoSession(string path)
    {
        // Act
        using var response = await _host.NewBrowser().Get(path);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.Location.ShouldBeNull();
        _host.Api.Requests.ShouldBeEmpty();
    }

    [TestCase("/api/v1/x")]
    [TestCase("/hubs/x")]
    public async Task GetApi_ReturnsForbidden_WhenCsrfHeaderIsMissing(string path)
    {
        // Arrange
        var browser = await _host.SignedInBrowser(TimeSpan.FromMinutes(4));
        var calls = _host.Provider.BackchannelCalls;

        // Act
        using var response = await browser.Navigate(path);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        _host.Api.Requests.ShouldBeEmpty();
        _host.Provider.BackchannelCalls.ShouldBe(calls);
    }

    [Test]
    public async Task GetApi_ReturnsServiceUnavailable_WhenTokenExpiredAndProviderIsUnavailable()
    {
        // Arrange
        var browser = await _host.SignedInBrowser(TimeSpan.FromSeconds(1));
        _host.Provider.Failure = ProviderFailure.Unavailable;
        _clock.Advance(TimeSpan.FromSeconds(2));

        // Act
        using var response = await browser.Get(ApiPath);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.Content.Headers.ContentType?.MediaType.ShouldBe(ProblemJson);
        _host.Api.Requests.ShouldBeEmpty();
    }

    [Test]
    public async Task GetApi_ReturnsBadGateway_WhenApiIsUnreachable()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();
        await _host.Api.Stop();

        // Act
        using var response = await browser.Get(ApiPath);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        response.Content.Headers.ContentType?.MediaType.ShouldBe(ProblemJson);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain(new Uri(_host.Api.Address).Authority);
    }

    [Test]
    public async Task GetApi_LogsNoQueryOrToken_WhenRequestIsForwarded()
    {
        // Arrange
        var browser = await _host.SignedInBrowser();

        // Act
        using var response = await browser.Get($"{ApiPath}?access_token=query-secret-77");

        // Assert
        _host.Api.Requests.ShouldHaveSingleItem().PathAndQuery.ShouldEndWith("query-secret-77");
        _host.Logs().SelectMany(LogCapture.Texts).Where(text => text.Contains("query-secret-77")).ShouldBeEmpty();
        _host.AssertLogsArePrivate(browser);
    }

    // Claims to speak for another client and another caller.
    private static HttpRequestMessage ForgedRequest()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, ApiPath);
        string[] names =
        [
            "Forwarded",
            "X-Forwarded-For",
            "X-Forwarded-Host",
            "X-Forwarded-Proto",
            "X-Forwarded-Prefix",
        ];
        foreach (var name in names)
            request.Headers.TryAddWithoutValidation(name, "for=evil.test");

        request.Headers.TryAddWithoutValidation("Authorization", "Bearer evil.test");
        return request;
    }

    private string SubjectAtApi(string path)
    {
        var request = _host.Api.Requests.Single(request => request.PathAndQuery == path);
        return _host.Provider.SubjectOf(request.Header("Authorization")["Bearer ".Length..]);
    }
}
