using System.Net;
using GameOver.Web.Host.Csrf;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace GameOver.Web.Host.IntegrationTests;

public sealed class ErrorHandlingTests
{
    private const string Sentinel = "sentinel-7f3c";
    private const string Probe = "/test/throw.probe";

    [Test]
    public async Task GetProbe_ReturnsProblemWithoutDetails_WhenEndpointThrows()
    {
        // Arrange
        await using var factory = new PanelHostFactory(configureServices: AddThrowingProbe);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri(Probe, UriKind.Relative));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        response.Headers.GetValues(HeaderNames.XContentTypeOptions).ShouldBe(["nosniff"]);
        response.Headers.GetValues(HeaderNames.StrictTransportSecurity).ShouldHaveSingleItem();
        response.Headers.GetValues(HeaderNames.ContentSecurityPolicy).ShouldBe(["frame-ancestors 'none'"]);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain(Sentinel);
        body.ShouldContain("\"traceId\"");
        body.ShouldNotContain(nameof(InvalidOperationException));
        var error = factory.Logs().Where(record => record.Level >= LogLevel.Error).ShouldHaveSingleItem();
        error.Category.ShouldBe("GameOver.Web.Host.ErrorHandling.UnhandledExceptionHandler");
        error.Exception.ShouldNotBeNull().Message.ShouldBe(Sentinel);
    }

    private static void AddThrowingProbe(IServiceCollection services) =>
        services.AddSingleton<IStartupFilter>(
            new ProbeStartupFilter(endpoints => endpoints.MapGet(Probe, Throw).RequireCsrf(CsrfCheck.None))
        );

    private static Task Throw(HttpContext context) => throw new InvalidOperationException(Sentinel);
}
