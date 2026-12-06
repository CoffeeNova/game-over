using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GameOver.Host.IntegrationTests;

public sealed class UserSecretsTests
{
    [Test]
    public async Task Configuration_IncludesUserSecrets_WhenEnvironmentIsDevelopment()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString, environmentName: "Development");

        // Act
        var providers = Providers(factory);

        // Assert
        providers.Count(IsUserSecrets).ShouldBe(1);
    }

    [Test]
    public async Task Configuration_ExcludesUserSecrets_WhenEnvironmentIsProduction()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString, environmentName: "Production");

        // Act
        var providers = Providers(factory);

        // Assert
        providers.ShouldNotContain(provider => IsUserSecrets(provider));
    }

    [Test]
    public async Task Configuration_OrdersUserSecretsBeforeEnvironmentVariables()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString, environmentName: "Development");

        // Act
        var providers = Providers(factory);

        // Assert
        var userSecrets = providers.FindIndex(IsUserSecrets);
        userSecrets.ShouldBeGreaterThanOrEqualTo(0);
        providers
            .Select((provider, index) => (provider, index))
            .Where(entry => entry.provider is EnvironmentVariablesConfigurationProvider)
            .ShouldAllBe(entry => entry.index > userSecrets);
    }

    [Test]
    public async Task Host_RunsOutsideDevelopment_ByDefault()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);

        // Act
        var environment = factory.Services.GetRequiredService<IHostEnvironment>();

        // Assert
        environment.IsDevelopment().ShouldBeFalse();
    }

    private static List<IConfigurationProvider> Providers(GameOverFactory factory) =>
        [.. ((IConfigurationRoot)factory.Services.GetRequiredService<IConfiguration>()).Providers];

    private static bool IsUserSecrets(IConfigurationProvider provider) =>
        provider is JsonConfigurationProvider { Source.Path: "secrets.json" };
}
