using System.Net;
using System.Text.Json;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class RegistrationValidationTests
{
    private const string Registrations = "/api/v1/registrations";

    [Test]
    public async Task Register_Returns400_WhenEmailIsMissing()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync(Registrations, new { password = "abcdefgh1" });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var errorKeys = await ReadErrorKeys(response);
        errorKeys.ShouldContain("email", StringComparer.OrdinalIgnoreCase);
    }

    [Test]
    public async Task Register_Returns400_WhenEmailIsMalformed()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        using var client = factory.CreateClient();
        var request = new { email = "not-an-email", password = "abcdefgh1" };

        // Act
        using var response = await client.PostAsJsonAsync(Registrations, request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Register_Returns400_WhenPasswordExceeds1024Characters()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        using var client = factory.CreateClient();
        var request = new { email = "a@example.com", password = new string('a', 1025) };

        // Act
        using var response = await client.PostAsJsonAsync(Registrations, request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Register_Returns400_WhenPasswordIsMissing()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync(Registrations, new { email = "a@example.com" });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errorKeys = await ReadErrorKeys(response);
        errorKeys.ShouldContain("password", StringComparer.OrdinalIgnoreCase);
    }

    [Test]
    public async Task Register_Returns400_WhenPasswordIsOnlyWhitespace()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        using var client = factory.CreateClient();
        var request = new { email = "a@example.com", password = new string(' ', 15) };

        // Act
        using var response = await client.PostAsJsonAsync(Registrations, request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errorKeys = await ReadErrorKeys(response);
        errorKeys.ShouldContain("password", StringComparer.OrdinalIgnoreCase);
    }

    [Test]
    public async Task Register_Returns202_WhenShapeIsValid()
    {
        // Arrange
        var database = await RegistrationDatabase.Create();
        await using var factory = new GameOverFactory(database.ConnectionString);
        using var client = factory.CreateClient();
        var request = new { email = "a@example.com", password = "abcdefgh1" };

        // Act
        using var response = await client.PostAsJsonAsync(Registrations, request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    private static async Task<IReadOnlyList<string>> ReadErrorKeys(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return [.. problem.RootElement.GetProperty("errors").EnumerateObject().Select(property => property.Name)];
    }
}
