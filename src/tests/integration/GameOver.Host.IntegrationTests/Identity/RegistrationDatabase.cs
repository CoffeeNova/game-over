using System.Net;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Identity;

internal sealed class RegistrationDatabase
{
    private const string Registrations = "/api/v1/registrations";
    public const string UsersTable = "identity.users";
    public const string SentEmailsTable = "identity.sent_emails";

    private const string UserRows = "SELECT count(*) FROM identity.users";
    private const string Users = "SELECT id, email, user_name, email_confirmed, created_at FROM identity.users";
    private const string PendingRows = "SELECT count(*) FROM identity.pending_registrations";
    private const string PendingOfVerified = """
        SELECT count(*) FROM identity.pending_registrations pending
        JOIN identity.users users ON users.id = pending.user_id
        WHERE users.email_confirmed
        """;
    private const string SentRows = "SELECT count(*) FROM identity.sent_emails";
    private const string PendingRegistrations =
        "SELECT locale, password_hash FROM identity.pending_registrations ORDER BY created_at";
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
        var hasRow = await reader.ReadAsync(CancellationToken);
        hasRow.ShouldBeTrue("no user row");
        var row = new ParentRow(
            reader.GetGuid(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetBoolean(3),
            reader.GetFieldValue<DateTimeOffset>(4)
        );
        var hasMoreRows = await reader.ReadAsync(CancellationToken);
        hasMoreRows.ShouldBeFalse("more than one user row");
        return row;
    }

    public async Task<long> CountPendingRegistrations()
    {
        await using var connection = await Open();
        return await Count(connection, PendingRows);
    }

    public async Task<long> CountSentEmails()
    {
        await using var connection = await Open();
        return await Count(connection, SentRows);
    }

    public async Task<long> CountPendingRegistrationsOfVerifiedAccounts()
    {
        await using var connection = await Open();
        return await Count(connection, PendingOfVerified);
    }

    public async Task<IReadOnlyList<PendingRow>> ListPendingRegistrations()
    {
        await using var connection = await Open();
        await using var command = new NpgsqlCommand(PendingRegistrations, connection);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken);
        var rows = new List<PendingRow>();
        while (await reader.ReadAsync(CancellationToken))
            rows.Add(new PendingRow(reader.GetString(0), reader.GetString(1)));

        return rows;
    }

    // Holds back every INSERT into the table until all requests have reached the database, so the race always
    // happens. Requests that wait for the advisory lock count as blocked too.
    public async Task<HttpStatusCode[]> RaceRegistrations(
        HttpClient client,
        object body,
        int count,
        string lockedTable = UsersTable
    )
    {
        await using var blocker = await Open();
        await using var transaction = await blocker.BeginTransactionAsync(CancellationToken);
        await using var block = new NpgsqlCommand($"LOCK TABLE {lockedTable} IN SHARE MODE", blocker, transaction);
        await block.ExecuteNonQueryAsync(CancellationToken);

        var statuses = Enumerable
            .Range(0, count)
            .Select(_ => StatusOf(client.PostAsJsonAsync(Registrations, body)))
            .ToList();
        await WaitUntilBlocked(count);
        await transaction.RollbackAsync(CancellationToken);
        return await Task.WhenAll(statuses);
    }

    private static async Task<HttpStatusCode> StatusOf(Task<HttpResponseMessage> post)
    {
        using var response = await post;
        return response.StatusCode;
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

    internal sealed record ParentRow(
        Guid Id,
        string Email,
        string UserName,
        bool EmailConfirmed,
        DateTimeOffset CreatedAt
    );

    internal sealed record PendingRow(string Locale, string PasswordHash);
}
