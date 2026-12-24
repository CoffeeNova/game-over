using System.Net;
using GameOver.Web.Host.Csrf;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Web.Host.IntegrationTests.Csrf;

public sealed class CsrfEndpointTests
{
    // The panel's page, and the files a development build serves without an entry in the asset manifest.
    private static readonly string[] _panelFileRoutes = ["/{*path:nonfile}", "/{**path:file}"];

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

    [Test]
    public void Endpoints_DeclareCsrfCheck_WhenHostIsBuilt()
    {
        // Act
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints;

        // Assert
        var routes = endpoints.OfType<RouteEndpoint>().ToList();
        var checkedEndpoints = routes.Where(endpoint => !IsPanelFile(endpoint)).ToList();
        checkedEndpoints.ShouldNotBeEmpty();
        routes
            .Where(endpoint => endpoint.Metadata.GetMetadata<CsrfMetadata>() is null)
            .Select(endpoint => endpoint.RoutePattern.RawText)
            .ShouldBeEmpty();
        checkedEndpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<CsrfMetadata>()?.Check == CsrfCheck.None)
            .ShouldAllBe(endpoint => endpoint.RoutePattern.RawText == "/auth/login");
    }

    [Test]
    public async Task GetAuth_ReturnsNotFound_WhenPathIsUnknown([Values("GET", "POST")] string method)
    {
        // Arrange
        using var request = new HttpRequestMessage(new HttpMethod(method), "/auth/unknown");
        request.Headers.Add("X-CSRF", "1");

        // Act
        using var response = await _client.SendAsync(request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [Test]
    public async Task GetAuth_ReturnsForbidden_WhenHeaderIsMissing()
    {
        // Act
        using var response = await _client.GetAsync(new Uri("/auth/unknown", UriKind.Relative));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
    }

    private static bool IsPanelFile(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<StaticAssetDescriptor>() is not null
        || _panelFileRoutes.Contains(endpoint.RoutePattern.RawText);
}
