using System.Net;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Identity;

internal sealed class RegistrationDatabase
{
    private const string Registrations = "/api/v1/registrations";
    private const string UserRows = """SELECT count(*) FROM identity."AspNetUsers" """;
    private const string Users = """SELECT "Id", "Email", "UserName", "EmailConfirmed" FROM identity."AspNetUsers" """;
    private const string BlockInserts = """LOCK TABLE identity."AspNetUsers" IN SHARE MODE""";
    private const string BlockedBackends = """
        SELECT count(*) FROM pg_stat_activity
        WHERE datname = current_database() AND wait_event_type = 'Lock'
        """;

    private RegistrationDatabase(string connectionString)
    {
        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    public static async Task<RegistrationDatabase> Create()
    {
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);
        await using var factory = new GameOverFactory(connectionString);
        await Migrate(factory);
        return new RegistrationDatabase(connectionString);
    }

    public static async Task Migrate(GameOverFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        foreach (var migrator in scope.ServiceProvider.GetServices<IModuleMigrator>())
            await migrator.Migrate(CancellationToken);
    }

    public async Task<long> CountUsers()
    {
        await using var connection = await Open();
        return await Count(connection, UserRows);
    }

    public async Task<ParentRow> SingleUser()
    {
        await using var connection = await Open();
        await using var command = new NpgsqlCommand(Users, connection);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken);
        (await reader.ReadAsync(CancellationToken)).ShouldBeTrue("no user row");
        var row = new ParentRow(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetBoolean(3));
        (await reader.ReadAsync(CancellationToken)).ShouldBeFalse("more than one user row");
        return row;
    }

    // Holds back every INSERT until all requests have passed the existence check, so the race always happens.
    public async Task<HttpStatusCode[]> RaceRegistrations(HttpClient client, object body, int count)
    {
        await using var blocker = await Open();
        await using var transaction = await blocker.BeginTransactionAsync(CancellationToken);
        await using var block = new NpgsqlCommand(BlockInserts, blocker, transaction);
        await block.ExecuteNonQueryAsync(CancellationToken);

        var statuses = Enumerable
            .Range(0, count)
            .Select(_ => StatusOf(client.PostAsJsonAsync(Registrations, body)))
            .ToList();
        await WaitUntilBlocked(count);
        await transaction.RollbackAsync(CancellationToken);
        return await Task.WhenAll(statuses);
    }

    // The host has no global exception handler yet (E01-F01-S06): Kestrel answers the unique violation with 500, but
    // TestServer rethrows it to the client. Only that exception stands for 500; anything else still fails the test.
    private static async Task<HttpStatusCode> StatusOf(Task<HttpResponseMessage> post)
    {
        try
        {
            using var response = await post;
            return response.StatusCode;
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return HttpStatusCode.InternalServerError;
        }
    }

    private async Task WaitUntilBlocked(int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var connection = await Open();
        while (await Count(connection, BlockedBackends) < count)
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
    }

    private async Task<NpgsqlConnection> Open()
    {
        // Every test has its own database: pooled connections would pile up on the shared server.
        var builder = new NpgsqlConnectionStringBuilder(ConnectionString) { Pooling = false };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(CancellationToken);
        return connection;
    }

    private static async Task<long> Count(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(CancellationToken))!;
    }

    internal sealed record ParentRow(Guid Id, string Email, string UserName, bool EmailConfirmed);
}
