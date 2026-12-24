using Microsoft.Net.Http.Headers;

namespace GameOver.Web.Host.IntegrationTests;

public sealed class SecurityHeaderTests
{
    private PanelHostFactory _factory;
    private HttpClient _client;

    [OneTimeSetUp]
    public void StartHost()
    {
        _factory = new PanelHostFactory();
        _client = _factory.CreateClient();
    }

    [OneTimeTearDown]
    public async Task StopHost()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [TestCase("/")]
    [TestCase("/auth/user")]
    [TestCase("/api/v1/x")]
    public async Task GetPath_SetsSecurityHeaders_WhenRequested(string path)
    {
        // Act
        using var response = await _client.GetAsync(new Uri(path, UriKind.Relative));

        // Assert
        response.Headers.GetValues(HeaderNames.XContentTypeOptions).ShouldBe(["nosniff"]);
        response.Headers.GetValues(HeaderNames.StrictTransportSecurity).ShouldHaveSingleItem();
        var policy = response.Headers.TryGetValues(HeaderNames.ContentSecurityPolicy, out var values)
            ? values
            : response.Content.Headers.GetValues(HeaderNames.ContentSecurityPolicy);
        policy.ShouldBe(["frame-ancestors 'none'"]);
    }
}
