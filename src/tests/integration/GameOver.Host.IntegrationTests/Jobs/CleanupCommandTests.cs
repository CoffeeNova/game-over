using GameOver.Host.IntegrationTests.Devices;
using GameOver.Host.IntegrationTests.Migrations;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Jobs;

public sealed class CleanupCommandTests
{
    private const string Cleanup = "cleanup";

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Program_RunsDevicesCleanupAndExitsZero_WhenDatabaseIsMigrated()
    {
        // Arrange
        var database = await MigratedDatabase.Create();

        // Act
        var result = await HostProcess.Run([Cleanup], database.ConnectionString, CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("Running cleanup devices-pairings");
        result.Output.ShouldContain("Running cleanup devices-accounts");
    }

    [Test]
    public async Task Program_RunsLaterJobsAndExitsOne_WhenOneJobFails()
    {
        // Arrange
        var database = await MigratedDatabase.Create();
        await DropPairings(database.ConnectionString);

        // Act
        var result = await HostProcess.Run([Cleanup], database.ConnectionString, CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("Cleanup devices-pairings failed");
        result.Output.ShouldContain("Running cleanup devices-accounts");
    }

    [Test]
    public async Task Program_ExitsOne_WhenAJobReportsFailedRows()
    {
        // Arrange
        var database = await MigratedDatabase.Create();
        await SaveAbandonedPairing(database.ConnectionString);

        // Act
        var result = await HostProcess.Run([Cleanup], database.ConnectionString, CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("Cleanup devices-pairings failed for 1 rows");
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

    // The host process cannot reach an identity provider, so the release of this pairing fails.
    private static async Task SaveAbandonedPairing(string connectionString)
    {
        await using var factory = new GameOverFactory(connectionString);
        var pairing = StoredPairings.Abandoned("BCDFGHJB", DateTimeOffset.UtcNow.AddHours(-1));
        await StoredPairings.Save(factory.Services, pairing);
    }

    private static async Task DropPairings(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(CancellationToken);
        await using var command = new NpgsqlCommand("DROP TABLE devices.pairings", connection);
        await command.ExecuteNonQueryAsync(CancellationToken);
    }
}
