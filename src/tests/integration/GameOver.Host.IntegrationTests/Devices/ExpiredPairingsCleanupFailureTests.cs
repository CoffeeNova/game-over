using GameOver.Devices.Application.Pairing.CompensatePairings;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Npgsql;
using NSubstitute.ExceptionExtensions;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class ExpiredPairingsCleanupFailureTests
{
    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Run_LogsCompensationFailure_WhenDeletesFailToo()
    {
        // Arrange
        var database = await MigratedDatabase.Create();
        await using var factory = new GameOverFactory(database.ConnectionString, FailCompensation);
        var services = factory.Services;
        var logs = services.GetRequiredService<FakeLogCollector>();
        await DropPairings(database.ConnectionString);

        // Act
        var run = () => CleanupJobs.Run(services, "devices-pairings");

        // Assert
        await Should.ThrowAsync<PostgresException>(run);
        logs.GetSnapshot().ShouldContain(record => record.Exception is TimeoutException);
    }

    private static void FailCompensation(IServiceCollection services)
    {
        var compensation = Substitute.For<IPairingCompensation>();
        compensation.Run(Arg.Any<CancellationToken>()).ThrowsAsyncForAnyArgs(new TimeoutException());
        services.AddLogging(logging => logging.AddFakeLogging()).AddSingleton(compensation);
    }

    private static async Task DropPairings(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(CancellationToken);
        await using var command = new NpgsqlCommand("DROP TABLE devices.pairings", connection);
        await command.ExecuteNonQueryAsync(CancellationToken);
    }
}
