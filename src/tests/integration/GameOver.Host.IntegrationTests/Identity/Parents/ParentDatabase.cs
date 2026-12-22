using System.Net;
using GameOver.Host.IntegrationTests.Migrations;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

internal sealed class ParentDatabase
{
    private readonly string _connectionString;

    public ParentDatabase(string connectionString) => _connectionString = connectionString;

    public Task<long> CountParents(CancellationToken cancellationToken) =>
        Count("SELECT count(*) FROM identity.parents", cancellationToken);

    public Task<string?> SingleEmail(CancellationToken cancellationToken) =>
        SingleValue("SELECT email FROM identity.parents", cancellationToken);

    public async Task<string?> Login(string subject, CancellationToken cancellationToken)
    {
        await using var connection = await Open(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT login FROM identity.parents WHERE subject = @subject",
            connection
        );
        command.Parameters.AddWithValue("subject", subject);
        var value = await command.ExecuteScalarAsync(cancellationToken);
        value.ShouldNotBeNull("no parent row");
        return value is DBNull ? null : (string)value;
    }

    public async Task<HttpStatusCode[]> RacePosts(
        TokenTestHost host,
        string token,
        int count,
        CancellationToken cancellationToken
    )
    {
        await using var blocker = await Open(cancellationToken);
        await using var transaction = await blocker.BeginTransactionAsync(cancellationToken);
        await using var block = new NpgsqlCommand("LOCK TABLE identity.parents IN SHARE MODE", blocker, transaction);
        await block.ExecuteNonQueryAsync(cancellationToken);
        var requests = Enumerable.Range(0, count).Select(_ => Post(host, token)).ToArray();
        await DatabaseInspector.WaitUntilBlocked(_connectionString, count, cancellationToken);
        await transaction.RollbackAsync(cancellationToken);
        return await Task.WhenAll(requests);
    }

    private async Task<string?> SingleValue(string sql, CancellationToken cancellationToken)
    {
        await using var connection = await Open(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var hasRow = await reader.ReadAsync(cancellationToken);
        hasRow.ShouldBeTrue("no parent row");
        var value = await reader.IsDBNullAsync(0, cancellationToken) ? null : reader.GetString(0);
        var hasMoreRows = await reader.ReadAsync(cancellationToken);
        hasMoreRows.ShouldBeFalse("more than one parent row");
        return value;
    }

    private static async Task<HttpStatusCode> Post(TokenTestHost host, string token)
    {
        using var response = await host.Send(new HttpRequestMessage(HttpMethod.Post, "/api/v1/parents"), token);
        return response.StatusCode;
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
