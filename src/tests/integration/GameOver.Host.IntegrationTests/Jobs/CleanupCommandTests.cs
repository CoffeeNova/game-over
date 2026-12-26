using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Host.IntegrationTests.Devices;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Host.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.Host.IntegrationTests.Jobs;

public sealed class CleanupCommandTests
{
    private const string Cleanup = "cleanup";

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
        result.Output.ShouldContain("Running cleanup families-outbox");
    }

    [Test]
    public async Task RunCleanupJobs_LogsNoExceptionMessage_WhenJobThrows()
    {
        // Arrange
        var database = await MigratedDatabase.Create();
        await using var factory = new GameOverFactory(database.ConnectionString, services =>
        {
            services.AddFakeLogging();
            services.AddScoped<ICleanupJob, FailingJob>();
        });

        // Act
        var exitCode = await factory.Services.RunCleanupJobs(CancellationToken);

        // Assert
        exitCode.ShouldBe(1);
        var records = factory.Services.GetFakeLogCollector().GetSnapshot();
        var jobRecords = records.Where(record => LogCapture.IsFrom(record, "GameOver.Host.Jobs")).ToList();
        var error = jobRecords.Where(record => record.Level == LogLevel.Error).ShouldHaveSingleItem();
        error.Message.ShouldContain("failing-job");
        error.Message.ShouldContain(nameof(FailingJob));
        error.Message.ShouldNotContain(".cs:");
        jobRecords.SelectMany(LogCapture.Texts).ShouldAllBe(text => !text.Contains("private-"));
    }

    [Test]
    public async Task Program_RunsLaterJobsAndExitsOne_WhenOneJobFails()
    {
        // Arrange
        var database = await MigratedDatabase.Create();
        await StoredPairings.DropTable(database.ConnectionString);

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

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    // The host process cannot reach an identity provider, so the release of this pairing fails.
    private static async Task SaveAbandonedPairing(string connectionString)
    {
        await using var factory = new GameOverFactory(connectionString);
        var pairing = StoredPairings.Abandoned("BCDFGHJB", DateTimeOffset.UtcNow.AddHours(-1));
        await StoredPairings.Save(factory.Services, pairing);
    }

    private sealed class FailingJob : ICleanupJob
    {
        public string Name => "failing-job";

        public Task<CleanupJobResult> Run(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("private-message", new FormatException("private-inner-message"));
    }
}
