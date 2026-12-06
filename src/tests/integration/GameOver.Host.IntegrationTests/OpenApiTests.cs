using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace GameOver.Host.IntegrationTests;

public sealed class OpenApiTests
{
    private const string DocumentName = "v1";

    [Test]
    public async Task OpenApiDocument_IsNotServed_AtRuntime()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task OpenApiDocument_ContainsOnlyApiV1Routes()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString, services =>
            services.AddTransient<IStartupFilter, ProbeEndpointsStartupFilter>()
        );

        // Act
        var document = await GetDocument(factory);

        // Assert
        document.Paths.Keys.ShouldContain(ProbeEndpointsStartupFilter.IncludedRoute);
        document.Paths.Keys.ShouldNotContain(ProbeEndpointsStartupFilter.ExcludedRoute);
    }

    [Test]
    public async Task OpenApiDocument_HasTitleAndVersion()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);

        // Act
        var document = await GetDocument(factory);

        // Assert
        document.Info.Title.ShouldBe("Game Over API");
        document.Info.Version.ShouldBe("v1");
    }

    private static Task<OpenApiDocument> GetDocument(GameOverFactory factory)
    {
        var provider = factory.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>(DocumentName);
        return provider.GetOpenApiDocumentAsync(CancellationToken.None);
    }

    private sealed class ProbeEndpointsStartupFilter : IStartupFilter
    {
        public const string IncludedRoute = "/api/v1/openapi-probe";
        public const string ExcludedRoute = "/openapi-probe-outside";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                next(app);
                app.UseRouting();
                app.UseEndpoints(endpoints =>
                {
                    endpoints.MapGet(IncludedRoute, () => TypedResults.Ok());
                    endpoints.MapGet(ExcludedRoute, () => TypedResults.Ok());
                });
            };
    }
}
