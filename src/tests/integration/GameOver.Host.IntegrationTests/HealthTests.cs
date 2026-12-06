using System.Net;

namespace GameOver.Host.IntegrationTests;

public sealed class HealthTests
{
    [Test]
    public async Task Live_Returns200_WhenProcessIsUp()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task Ready_Returns200_WhenDatabaseIsReachable()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task Ready_Returns503_WhenDatabaseIsUnreachable()
    {
        // Arrange
        await using var factory = new GameOverFactory(
            "Host=127.0.0.1;Port=1;Timeout=2;Username=x;Password=x;Database=x"
        );
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }
}
