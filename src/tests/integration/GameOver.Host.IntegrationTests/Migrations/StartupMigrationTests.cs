using System.Net;

namespace GameOver.Host.IntegrationTests.Migrations;

public sealed class StartupMigrationTests
{
    [Test]
    public async Task Startup_DoesNotApplyMigrations_WhenApiStarts()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var connectionString = await DatabaseInspector.CreateDatabase(cancellationToken);
        await using var factory = new GameOverFactory(connectionString);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), cancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var schema in DatabaseInspector.ModuleSchemas)
        {
            var exists = await DatabaseInspector.SchemaExists(connectionString, schema, cancellationToken);
            exists.ShouldBeFalse(schema);
        }
    }
}
