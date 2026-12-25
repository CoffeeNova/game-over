using System.Net;
using System.Text.RegularExpressions;

namespace GameOver.Web.Host.IntegrationTests;

public sealed partial class PanelFileTests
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
    [TestCase("/index.html")]
    [TestCase("/family/children")]
    public async Task GetPage_ReturnsIndex_WhenPathHasNoExtension(string path)
    {
        // Act
        using var response = await _client.GetAsync(new Uri(path, UriKind.Relative));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/html");
        response.Headers.CacheControl?.ToString().ShouldBe("no-cache");
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("<div id=\"app\">");
    }

    [Test]
    public async Task GetPage_ReferencesExistingScript_WhenIndexIsServed()
    {
        // Arrange
        var body = await _client.GetStringAsync(new Uri("/", UriKind.Relative));
        var script = ScriptSource().Match(body).Groups["source"].Value;

        // Act
        using var response = await _client.GetAsync(new Uri($"/{script}", UriKind.Relative));

        // Assert
        body.ShouldNotContain("#[");
        script.ShouldStartWith("_framework/");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [TestCase("/missing.js")]
    [TestCase("/_framework/missing.js")]
    public async Task GetFile_ReturnsNotFound_WhenFileIsMissing(string path)
    {
        // Act
        using var response = await _client.GetAsync(new Uri(path, UriKind.Relative));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [GeneratedRegex("<script src=\"(?<source>[^\"]+)\"")]
    private static partial Regex ScriptSource();
}
