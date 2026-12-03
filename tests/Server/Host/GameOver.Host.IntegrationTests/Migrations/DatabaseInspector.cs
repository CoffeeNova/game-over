using Npgsql;

namespace GameOver.Host.IntegrationTests.Migrations;

/// <summary>
/// Creates isolated databases in the shared PostgreSQL container and reads their migration state.
/// </summary>
internal static class DatabaseInspector
{
    public static IReadOnlyList<string> ModuleSchemas { get; } =
    ["identity", "families", "devices", "policies", "usage", "security", "notifications"];

    public static async Task<string> CreateDatabase(CancellationToken cancellationToken)
    {
        var name = $"test_{Guid.NewGuid():N}";
        await using var connection = new NpgsqlConnection(PostgresFixture.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return new NpgsqlConnectionStringBuilder(PostgresFixture.ConnectionString) { Database = name }.ConnectionString;
    }

    public static async Task<IReadOnlyList<string>> MigrationIds(
        string connectionString,
        string schema,
        CancellationToken cancellationToken
    )
    {
        // Only known schema names reach the SQL text below.
        if (!ModuleSchemas.Contains(schema))
            throw new ArgumentOutOfRangeException(nameof(schema), schema, "Unknown module schema.");

        var table = $"\"{schema}\".\"__EFMigrationsHistory\"";
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var exists = new NpgsqlCommand("SELECT to_regclass(@table) IS NOT NULL", connection);
        exists.Parameters.AddWithValue("table", table);
        if (await exists.ExecuteScalarAsync(cancellationToken) is not true)
            return [];

        await using var select = new NpgsqlCommand($"SELECT \"MigrationId\" FROM {table} ORDER BY 1", connection);
        await using var reader = await select.ExecuteReaderAsync(cancellationToken);
        List<string> ids = [];
        while (await reader.ReadAsync(cancellationToken))
            ids.Add(reader.GetString(0));
        return ids;
    }

    public static async Task<bool> SchemaExists(
        string connectionString,
        string schema,
        CancellationToken cancellationToken
    )
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM information_schema.schemata WHERE schema_name = @schema)",
            connection
        );
        command.Parameters.AddWithValue("schema", schema);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }
}
