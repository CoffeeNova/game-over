using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Authorization;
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
    private const string VerifiedPath = "/planted/verified";
    private const string BuiltPolicyPath = "/planted/built-policy";
    private const string FallbackPattern = "{**path:file}";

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
        using var factory = PlantedFactory(MapPlanted);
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
    public void Violations_ReportsNotAllowlisted_WhenUnlistedEndpointAllowsAnonymous()
    {
        // Arrange
        using var factory = PlantedFactory(MapAnonymous);
        using var client = factory.CreateClient();
        var endpoints = Endpoints(factory)
            .Where(endpoint => endpoint.DisplayName?.Contains(AnonymousPath) == true)
            .ToList();

        // Act
        var violations = EndpointAuthorization.Violations(endpoints);

        // Assert
        endpoints.Count.ShouldBe(1);
        violations.Count.ShouldBe(1);
        violations.Single().ShouldEndWith(": anonymous but not allowlisted");
    }

    [Test]
    public void Violations_ReturnsNone_WhenProductionHostMapsHealthEndpoints()
    {
        // Arrange
        using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        using var client = factory.CreateClient();
        var endpoints = Endpoints(factory)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/health/", StringComparison.Ordinal) == true)
            .ToList();

        // Act
        var violations = EndpointAuthorization.Violations(endpoints);

        // Assert
        endpoints.Count.ShouldBe(2);
        violations.ShouldBeEmpty();
    }

    [Test]
    public void Violations_ReportsNoPolicy_WhenAppMapsTheStaticAssetFallbackPattern()
    {
        // Arrange
        using var factory = PlantedFactory(endpoints => endpoints.MapFallback(FallbackPattern, () => "x"));
        using var client = factory.CreateClient();

        // Act
        var violations = EndpointAuthorization.Violations(Endpoints(factory));

        // Assert
        violations.Count.ShouldBe(1);
        violations.Single().ShouldEndWith(": no policy");
    }

    [Test]
    public void Violations_ReportsBoth_WhenBuiltPolicyHasParentAndDeviceSchemes()
    {
        // Arrange
        var policy = new AuthorizationPolicyBuilder(ParentPolicies.Scheme, DevicePolicies.Scheme)
            .RequireAuthenticatedUser()
            .Build();
        using var factory = PlantedFactory(endpoints =>
            endpoints.MapGet(BuiltPolicyPath, () => "x").RequireAuthorization(policy)
        );
        using var client = factory.CreateClient();

        // Act
        var violations = EndpointAuthorization.Violations(Endpoints(factory));

        // Assert
        violations.Count.ShouldBe(1);
        violations.Single().ShouldEndWith(": parent and device");
    }

    [Test]
    public void Violations_ReturnsNone_WhenEndpointHasOnlyVerifiedParentPolicy()
    {
        // Arrange
        using var factory = PlantedFactory(endpoints =>
            endpoints.MapGet(VerifiedPath, () => "x").RequireAuthorization(ParentPolicies.VerifiedParent)
        );
        using var client = factory.CreateClient();
        var endpoints = Endpoints(factory)
            .Where(endpoint => endpoint.DisplayName?.Contains(VerifiedPath) == true)
            .ToList();

        // Act
        var violations = EndpointAuthorization.Violations(endpoints);

        // Assert
        endpoints.Count.ShouldBe(1);
        violations.ShouldBeEmpty();
    }

    private static GameOverFactory PlantedFactory(Action<IEndpointRouteBuilder> map) =>
        new(PostgresFixture.ConnectionString, services =>
            services.AddSingleton<IStartupFilter>(new ProbeStartupFilter(map))
        );

    private static IReadOnlyList<Endpoint> Endpoints(GameOverFactory factory) =>
        [.. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints];

    private static void MapPlanted(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(NoPolicyPath, () => "x").RequireAuthorization();
        endpoints
            .MapGet(BothPath, () => "x")
            .RequireAuthorization(ParentPolicies.ParentToken, DevicePolicies.DeviceToken);
    }

    private static void MapAnonymous(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(AnonymousPath, () => "x").AllowAnonymous();
}
