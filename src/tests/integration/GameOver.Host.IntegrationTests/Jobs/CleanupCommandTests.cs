using GameOver.Host.IntegrationTests.Identity;
using GameOver.Host.IntegrationTests.Migrations;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Jobs;

public sealed class CleanupCommandTests
{
    private const string Cleanup = "cleanup";
    private const string InsertUser = """
        INSERT INTO identity.users
            (id, email, user_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
             access_failed_count, created_at)
        VALUES (@id, @email, @email, false, false, false, false, 0, @createdAt)
        """;
    private const string UserEmails = "SELECT email FROM identity.users";

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Program_RunsCleanupAndExitsZero()
    {
        // Arrange
        var database = await RegistrationDatabase.Create();
        await InsertUnverifiedUser(database, "old@example.com", DateTimeOffset.UtcNow - TimeSpan.FromDays(8));
        await InsertUnverifiedUser(database, "new@example.com", DateTimeOffset.UtcNow);

        // Act
        var result = await HostProcess.Run([Cleanup], database.ConnectionString, CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        var emails = await Emails(database);
        emails.ShouldBe(["new@example.com"]);
        result.Output.ShouldNotContain("example.com");
    }

    [Test]
    public async Task Program_ExitsWithNonZero_WhenCleanupCannotReachDatabase()
    {
        // Act
        var result = await HostProcess.Run(
            [Cleanup],
            "Host=127.0.0.1;Port=1;Timeout=2;Username=x;Password=x;Database=x",
            CancellationToken
        );

        // Assert
        result.ExitCode.ShouldNotBe(0, result.Output);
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

    private static async Task InsertUnverifiedUser(
        RegistrationDatabase database,
        string email,
        DateTimeOffset createdAt
    )
    {
        await using var connection = await Open(database);
        await using var command = new NpgsqlCommand(InsertUser, connection);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("email", email);
        command.Parameters.AddWithValue("createdAt", createdAt);
        await command.ExecuteNonQueryAsync(CancellationToken);
    }

    private static async Task<List<string>> Emails(RegistrationDatabase database)
    {
        await using var connection = await Open(database);
        await using var command = new NpgsqlCommand(UserEmails, connection);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken);
        List<string> emails = [];
        while (await reader.ReadAsync(CancellationToken))
            emails.Add(reader.GetString(0));

        return emails;
    }

    private static async Task<NpgsqlConnection> Open(RegistrationDatabase database)
    {
        // Every test has its own database: pooled connections would pile up on the shared server.
        var builder = new NpgsqlConnectionStringBuilder(database.ConnectionString) { Pooling = false };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(CancellationToken);
        return connection;
    }
}
