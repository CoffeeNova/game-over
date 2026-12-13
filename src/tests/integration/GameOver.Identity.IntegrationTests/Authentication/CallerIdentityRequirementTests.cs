using System.Security.Claims;
using GameOver.Identity.Api.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Identity.IntegrationTests.Authentication;

public sealed class CallerIdentityRequirementTests
{
    private const string PolicyName = "Probe";

    [Test]
    public async Task Handle_Succeeds_WhenPrincipalHasIdentityOfType()
    {
        // Arrange
        var principal = Principal("GameOver.Parent");

        // Act
        var result = await Authorize(principal, "GameOver.Parent");

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public async Task Handle_Fails_WhenOnlyOtherCallerIdentityExists()
    {
        // Arrange
        var principal = Principal("GameOver.Device");

        // Act
        var result = await Authorize(principal, "GameOver.Parent");

        // Assert
        result.Succeeded.ShouldBeFalse();
    }

    [Test]
    public async Task Handle_Fails_WhenTypeDiffersInCase()
    {
        // Arrange
        var principal = Principal("gameover.parent");

        // Act
        var result = await Authorize(principal, "GameOver.Parent");

        // Assert
        result.Succeeded.ShouldBeFalse();
    }

    [Test]
    public async Task Handle_Fails_WhenOnlyTokenIdentityExists()
    {
        // Arrange
        var principal = Principal("Federation");

        // Act
        var result = await Authorize(principal, "GameOver.Parent");

        // Assert
        result.Succeeded.ShouldBeFalse();
    }

    [Test]
    public async Task Handle_Fails_WhenOnlyOneOfTwoCombinedCallerIdentitiesExists()
    {
        // Arrange
        var principal = Principal("GameOver.Parent");
        var services = new ServiceCollection().AddLogging();
        services.AddAuthorization(options =>
            options.AddPolicy(PolicyName, policy =>
                policy.AddRequirements(
                    new CallerIdentityRequirement("GameOver.Parent"),
                    new CallerIdentityRequirement("GameOver.Device")
                )
            )
        );
        await using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();

        // Act
        var result = await authorization.AuthorizeAsync(principal, PolicyName);

        // Assert
        result.Succeeded.ShouldBeFalse();
    }

    private static ClaimsPrincipal Principal(string identityType) => new(new ClaimsIdentity([], identityType));

    private static async Task<AuthorizationResult> Authorize(ClaimsPrincipal principal, string identityType)
    {
        var services = new ServiceCollection().AddLogging();
        services.AddAuthorization(options =>
            options.AddPolicy(PolicyName, policy => policy.AddRequirements(new CallerIdentityRequirement(identityType)))
        );
        await using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        return await authorization.AuthorizeAsync(principal, PolicyName);
    }
}
