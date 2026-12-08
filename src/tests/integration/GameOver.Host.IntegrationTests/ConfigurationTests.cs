using System.Net;
using Microsoft.Extensions.Options;

namespace GameOver.Host.IntegrationTests;

[NonParallelizable]
public sealed class ConfigurationTests
{
    private const string ConnectionStringVariable = "Database__ConnectionString";

    [Test]
    public async Task Startup_Fails_WhenConnectionStringIsMissing()
    {
        // Arrange
        await using var factory = new GameOverFactory(connectionString: null);

        // Act
        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());

        // Assert
        exception.Message.ShouldContain(ConnectionStringVariable);
    }

    [Test]
    public async Task Startup_Fails_WhenSmtpHostIsMissing()
    {
        // Arrange
        var settings = new Dictionary<string, string?> { ["Notifications:Smtp:Host"] = string.Empty };
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString, settings: settings);

        // Act
        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());

        // Assert
        exception.Message.ShouldContain("Notifications__Smtp__Host");
    }

    [Test]
    public async Task Startup_BindsConnectionString_FromEnvironmentVariable()
    {
        // Arrange
        var previous = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        Environment.SetEnvironmentVariable(ConnectionStringVariable, PostgresFixture.ConnectionString);
        try
        {
            await using var factory = new GameOverFactory(connectionString: null);
            using var client = factory.CreateClient();

            // Act
            using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative));

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ConnectionStringVariable, previous);
        }
    }
}
