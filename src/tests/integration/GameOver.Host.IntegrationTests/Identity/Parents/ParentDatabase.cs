using System.Net;
using System.Net.Http.Headers;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

internal sealed class ParentDatabase
{
    private const string BlockedBackends = """
        SELECT count(*) FROM pg_stat_activity
        WHERE datname = current_database() AND wait_event_type = 'Lock'
        """;

    private readonly string _connectionString;

    public ParentDatabase(string connectionString) => _connectionString = connectionString;

    public Task<long> CountUsers(CancellationToken cancellationToken) =>
        Count("SELECT count(*) FROM identity.users", cancellationToken);

    public Task<long> CountLogins(CancellationToken cancellationToken) =>
        Count("SELECT count(*) FROM identity.user_logins", cancellationToken);

    public async Task<HttpStatusCode[]> RacePosts(
        HttpClient client,
        string token,
        int count,
        CancellationToken cancellationToken
    )
    {
        await using var blocker = await Open(cancellationToken);
        await using var transaction = await blocker.BeginTransactionAsync(cancellationToken);
        await using var block = new NpgsqlCommand("LOCK TABLE identity.users IN SHARE MODE", blocker, transaction);
        await block.ExecuteNonQueryAsync(cancellationToken);
        var requests = Enumerable.Range(0, count).Select(_ => Post(client, token, cancellationToken)).ToArray();
        await WaitUntilBlocked(count, cancellationToken);
        await transaction.RollbackAsync(cancellationToken);
        return await Task.WhenAll(requests);
    }

    private static async Task<HttpStatusCode> Post(HttpClient client, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/parents");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, cancellationToken);
        return response.StatusCode;
    }

    private async Task WaitUntilBlocked(int count, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while (await Count(BlockedBackends, timeout.Token) < count)
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
    }

    private async Task<long> Count(string sql, CancellationToken cancellationToken)
    {
        await using var connection = await Open(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private async Task<NpgsqlConnection> Open(CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(_connectionString) { Pooling = false };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
