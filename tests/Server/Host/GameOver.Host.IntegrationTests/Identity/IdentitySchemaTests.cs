using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Identity.Application;
using GameOver.Identity.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class IdentitySchemaTests
{
    private const string UsersTables = """
        SELECT count(*) FROM pg_tables
        WHERE schemaname = 'identity' AND tablename = 'AspNetUsers'
        """;

    private const string UniqueEmailIndexes = """
        SELECT count(*) FROM pg_indexes
        WHERE schemaname = 'identity' AND tablename = 'AspNetUsers'
            AND indexdef LIKE '%UNIQUE%' AND indexdef LIKE '%"NormalizedEmail"%'
        """;

    private const string UserRows = """SELECT count(*) FROM identity."AspNetUsers" """;

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task Migrate_CreatesUsersTable_WhenIdentityModuleMigrates()
    {
        // Arrange
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);
        await using var factory = new GameOverFactory(connectionString);

        // Act
        await RegistrationDatabase.Migrate(factory);

        // Assert
        (await Count(connectionString, UsersTables)).ShouldBe(1);
    }

    [Test]
    public async Task Migrate_CreatesUniqueNormalizedEmailIndex_WhenIdentityModuleMigrates()
    {
        // Arrange
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);
        await using var factory = new GameOverFactory(connectionString);

        // Act
        await RegistrationDatabase.Migrate(factory);

        // Assert
        (await Count(connectionString, UniqueEmailIndexes)).ShouldBe(1);
    }

    [Test]
    public async Task CreateAsync_DoesNotPersist_UntilUnitOfWorkSaves()
    {
        // Arrange
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);
        await using var factory = new GameOverFactory(connectionString);
        await RegistrationDatabase.Migrate(factory);
        await using var scope = factory.Services.CreateAsyncScope();

        // Act
        var result = await CreateUser(scope.ServiceProvider);
        var rowsBeforeSave = await Count(connectionString, UserRows);
        await SaveIdentityChanges(scope.ServiceProvider);

        // Assert
        result.Succeeded.ShouldBeTrue(string.Join(", ", result.Errors.Select(error => error.Code)));
        rowsBeforeSave.ShouldBe(0);
        (await Count(connectionString, UserRows)).ShouldBe(1);
    }

    private static Task<IdentityResult> CreateUser(IServiceProvider services)
    {
        var user = new ParentUser { Email = "x@example.com", UserName = "x@example.com" };
        return services.GetRequiredService<UserManager<ParentUser>>().CreateAsync(user, "abcdefgh1");
    }

    private static Task SaveIdentityChanges(IServiceProvider services) =>
        services.GetRequiredKeyedService<IUnitOfWork>(IdentityModule.Key).SaveChanges(CancellationToken);

    private static async Task<long> Count(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(CancellationToken))!;
    }
}
