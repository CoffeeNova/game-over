using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Authorization;

public sealed class EndpointAuthorizationTests
{
    private const string NoPolicyPath = "/planted/no-policy";
    private const string BothPath = "/planted/both";
    private const string AnonymousPath = "/planted/anonymous";

    [Test]
    public void Violations_ReturnsNone_WhenProductionHostIsBuilt()
    {
        // Arrange
        using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        using var client = factory.CreateClient();

        // Act
        var violations = EndpointAuthorization.Violations(Endpoints(factory));

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void Violations_ReportsBoth_WhenPlantedEndpointsAreMapped()
    {
        // Arrange
        using var factory = PlantedFactory();
        using var client = factory.CreateClient();

        // Act
        var violations = EndpointAuthorization.Violations(Endpoints(factory));

        // Assert
        violations.Count.ShouldBe(2);
        violations.ShouldContain(violation => violation.Contains(NoPolicyPath) && violation.EndsWith(": no policy"));
        violations.ShouldContain(violation =>
            violation.Contains(BothPath) && violation.EndsWith(": parent and device")
        );
    }

    [Test]
    public void Violations_AllowsAnonymous_WhenEndpointAllowsAnonymous()
    {
        // Arrange
        using var factory = PlantedFactory();
        using var client = factory.CreateClient();
        var endpoints = Endpoints(factory).Where(endpoint => endpoint.DisplayName?.Contains(AnonymousPath) == true);

        // Act
        var violations = EndpointAuthorization.Violations(endpoints);

        // Assert
        violations.ShouldBeEmpty();
    }

    private static GameOverFactory PlantedFactory() =>
        new(PostgresFixture.ConnectionString, services => services.AddTransient<IStartupFilter, PlantedFilter>());

    private static IReadOnlyList<Endpoint> Endpoints(GameOverFactory factory) =>
        [.. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints];

    private sealed class PlantedFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                next(app);
                app.UseRouting();
                app.UseEndpoints(MapPlanted);
            };

        private static void MapPlanted(IEndpointRouteBuilder endpoints)
        {
            endpoints.MapGet(NoPolicyPath, () => "x").RequireAuthorization();
            endpoints
                .MapGet(BothPath, () => "x")
                .RequireAuthorization(ParentPolicies.ParentToken, DevicePolicies.DeviceToken);
            endpoints.MapGet(AnonymousPath, () => "x").AllowAnonymous();
        }
    }
}
