using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Identity.Application;
using GameOver.Identity.Domain.Parents;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class IdentitySchemaTests
{
    private const string IdentityTables = """
        SELECT string_agg(tablename, ',' ORDER BY tablename) FROM pg_tables WHERE schemaname = 'identity'
        """;

    private const string UniqueAccountIndexes = """
        SELECT count(*) FROM pg_indexes
        WHERE schemaname = 'identity' AND tablename = 'parents'
            AND indexdef LIKE '%UNIQUE%' AND indexdef LIKE '%(issuer, subject)%'
        """;

    private const string NonUniqueEmailIndexes = """
        SELECT count(*) FROM pg_indexes
        WHERE schemaname = 'identity' AND tablename = 'parents'
            AND indexdef NOT LIKE '%UNIQUE%' AND indexdef LIKE '%(email)%'
        """;

    private const string ParentRows = "SELECT count(*) FROM identity.parents";

    private static readonly DateTimeOffset _createdAt = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Migrate_CreatesOnlyParentsTable_WhenIdentityModuleMigrates()
    {
        // Arrange
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);
        await using var factory = new GameOverFactory(connectionString);

        // Act
        await MigratedDatabase.Migrate(factory);

        // Assert
        var tables = await Scalar(connectionString, IdentityTables);
        tables.ShouldBe("__EFMigrationsHistory,parents");
        var uniqueAccountIndexes = await Scalar(connectionString, UniqueAccountIndexes);
        uniqueAccountIndexes.ShouldBe(1L);
        var emailIndexes = await Scalar(connectionString, NonUniqueEmailIndexes);
        emailIndexes.ShouldBe(1L);
    }

    [Test]
    public async Task Repository_PersistsParent_OnlyWhenUnitOfWorkSaves()
    {
        // Arrange
        var database = await MigratedDatabase.Create();
        await using var factory = new GameOverFactory(database.ConnectionString);
        await using var scope = factory.Services.CreateAsyncScope();
        var parent = Parent.Create("https://issuer.test", "subject-1", "parent@example.com", _createdAt);

        // Act
        scope.ServiceProvider.GetRequiredService<IRepository<Parent>>().Add(parent);
        var rowsBeforeSave = await Scalar(database.ConnectionString, ParentRows);
        await scope
            .ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(IdentityModule.Key)
            .SaveChanges(CancellationToken);

        // Assert
        rowsBeforeSave.ShouldBe(0L);
        await using var readScope = factory.Services.CreateAsyncScope();
        var stored = await readScope
            .ServiceProvider.GetRequiredService<IReadRepository<Parent>>()
            .GetById(parent.Id, CancellationToken);
        stored.ShouldNotBeNull();
        stored.Issuer.ShouldBe("https://issuer.test");
        stored.Subject.ShouldBe("subject-1");
        stored.Email.ShouldBe("parent@example.com");
        stored.CreatedAt.ShouldBe(_createdAt);
    }

    private static async Task<object?> Scalar(string connectionString, string sql)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(CancellationToken);
    }
}
