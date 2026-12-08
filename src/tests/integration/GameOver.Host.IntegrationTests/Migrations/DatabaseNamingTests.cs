using GameOver.Host.IntegrationTests.Identity;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Migrations;

public sealed class DatabaseNamingTests
{
    // The migrations history table keeps its EF Core default name (ADR-0020); its columns are snake_case. PostgreSQL
    // names its not-null constraints after the table, so those keep the upper-case letters too.
    private const string NonLowerCaseIdentifiers = """
        SELECT table_schema || '.' || table_name FROM information_schema.tables
        WHERE table_schema NOT IN ('pg_catalog', 'information_schema') AND table_name <> '__EFMigrationsHistory'
            AND table_name <> lower(table_name)
        UNION ALL
        SELECT table_schema || '.' || table_name || '.' || column_name FROM information_schema.columns
        WHERE table_schema NOT IN ('pg_catalog', 'information_schema') AND column_name <> lower(column_name)
        UNION ALL
        SELECT constraint_schema || '.' || constraint_name FROM information_schema.table_constraints
        WHERE constraint_schema NOT IN ('pg_catalog', 'information_schema') AND table_name <> '__EFMigrationsHistory'
            AND constraint_name <> lower(constraint_name)
        UNION ALL
        SELECT schemaname || '.' || indexname FROM pg_indexes
        WHERE schemaname NOT IN ('pg_catalog', 'information_schema') AND indexname <> lower(indexname)
        """;

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Migrate_CreatesOnlyLowerCaseIdentifiers_WhenAllModulesMigrate()
    {
        // Arrange
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);
        await using var factory = new GameOverFactory(connectionString);

        // Act
        await RegistrationDatabase.Migrate(factory);

        // Assert
        var names = await ReadNames(connectionString);
        names.ShouldBeEmpty();
    }

    private static async Task<IReadOnlyList<string>> ReadNames(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(CancellationToken);
        await using var command = new NpgsqlCommand(NonLowerCaseIdentifiers, connection);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken);
        List<string> names = [];
        while (await reader.ReadAsync(CancellationToken))
            names.Add(reader.GetString(0));
        return names;
    }
}
