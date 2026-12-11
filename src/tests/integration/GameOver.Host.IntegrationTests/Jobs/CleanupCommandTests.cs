using GameOver.Host.IntegrationTests.Migrations;

namespace GameOver.Host.IntegrationTests.Jobs;

// No module registers a cleanup job since the built-in registration was removed. When the next job arrives, add its
// tests here, including a non-zero exit when the job cannot reach the database.
public sealed class CleanupCommandTests
{
    private const string Cleanup = "cleanup";

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Program_ExitsZero_WhenNoJobIsRegistered()
    {
        // Arrange
        var database = await MigratedDatabase.Create();

        // Act
        var result = await HostProcess.Run([Cleanup], database.ConnectionString, CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Test]
    public async Task Program_RejectsUnknownCommand_ListingBothCommands()
    {
        // Act
        var result = await HostProcess.Run(["clean-up"], connectionString: null, CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2, result.Output);
        result.Output.ShouldContain("clean-up");
        result.Output.ShouldContain("migrate");
        result.Output.ShouldContain("cleanup");
    }
}
