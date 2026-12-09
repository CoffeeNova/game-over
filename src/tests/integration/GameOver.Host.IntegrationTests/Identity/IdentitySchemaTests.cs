using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Identity.Application;
using GameOver.Identity.Domain.Verification;
using GameOver.Identity.Infrastructure.Accounts;
using GameOver.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class IdentitySchemaTests
{
    private const string UsersTables = """
        SELECT count(*) FROM pg_tables
        WHERE schemaname = 'identity' AND tablename = 'users'
        """;

    private const string UniqueEmailIndexes = """
        SELECT count(*) FROM pg_indexes
        WHERE schemaname = 'identity' AND tablename = 'users'
            AND indexdef LIKE '%UNIQUE%' AND indexdef LIKE '%(normalized_email)%'
        """;

    private const string UserRows = "SELECT count(*) FROM identity.users";

    private const string InitialMigration = "20261206183048_Initial";

    private const string InsertUserWithoutCreatedAt = """
        INSERT INTO identity.users (id, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
            access_failed_count)
        VALUES (@id, false, false, false, false, 0)
        """;

    private const string ReadUserCreatedAt = "SELECT created_at FROM identity.users WHERE id = @id";

    private const string CreatedAtColumnDefault = """
        SELECT column_default FROM information_schema.columns
        WHERE table_schema = 'identity' AND table_name = 'users' AND column_name = 'created_at'
        """;

    private const string NewTables = """
        SELECT count(*) FROM pg_tables
        WHERE schemaname = 'identity' AND tablename IN ('pending_registrations', 'sent_emails')
        """;

    private const string UniqueTokenHashIndexes = """
        SELECT count(*) FROM pg_indexes
        WHERE schemaname = 'identity' AND tablename = 'pending_registrations'
            AND indexdef LIKE '%UNIQUE%' AND indexdef LIKE '%(token_hash)%'
        """;

    private const string PendingRegistrationUserIdIndexes = """
        SELECT count(*) FROM pg_indexes
        WHERE schemaname = 'identity' AND tablename = 'pending_registrations' AND indexdef LIKE '%(user_id)%'
            AND indexdef NOT LIKE '%UNIQUE%'
        """;

    private const string CascadingUserForeignKeys = """
        SELECT count(*) FROM pg_constraint
        WHERE contype = 'f' AND conrelid = 'identity.pending_registrations'::regclass
            AND confrelid = 'identity.users'::regclass AND confdeltype = 'c'
        """;

    private const string SentEmailsForeignKeys = """
        SELECT count(*) FROM pg_constraint WHERE contype = 'f' AND conrelid = 'identity.sent_emails'::regclass
        """;

    private const string SentEmailsIndexes = """
        SELECT count(*) FROM pg_indexes
        WHERE schemaname = 'identity' AND tablename = 'sent_emails'
            AND (indexdef LIKE '%(user_id, sent_at)%' OR indexdef LIKE '%(sent_at)%')
        """;

    private const string UsersLocaleColumns = """
        SELECT count(*) FROM information_schema.columns
        WHERE table_schema = 'identity' AND table_name = 'users' AND column_name = 'locale'
            AND is_nullable = 'YES' AND character_maximum_length = 16
        """;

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
        var usersTables = await Count(connectionString, UsersTables);
        usersTables.ShouldBe(1);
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
        var uniqueEmailIndexes = await Count(connectionString, UniqueEmailIndexes);
        uniqueEmailIndexes.ShouldBe(1);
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
        var userRows = await Count(connectionString, UserRows);
        userRows.ShouldBe(1);
    }

    [Test]
    public async Task Schema_HasPendingRegistrationsAndSentEmails()
    {
        // Arrange
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);
        await using var factory = new GameOverFactory(connectionString);

        // Act
        await RegistrationDatabase.Migrate(factory);

        // Assert
        var newTables = await Count(connectionString, NewTables);
        newTables.ShouldBe(2);
        var uniqueTokenHashIndexes = await Count(connectionString, UniqueTokenHashIndexes);
        uniqueTokenHashIndexes.ShouldBe(1);
        var pendingRegistrationUserIdIndexes = await Count(connectionString, PendingRegistrationUserIdIndexes);
        pendingRegistrationUserIdIndexes.ShouldBe(1);
        var cascadingUserForeignKeys = await Count(connectionString, CascadingUserForeignKeys);
        cascadingUserForeignKeys.ShouldBe(1);
        var sentEmailsForeignKeys = await Count(connectionString, SentEmailsForeignKeys);
        sentEmailsForeignKeys.ShouldBe(0);
        var sentEmailsIndexes = await Count(connectionString, SentEmailsIndexes);
        sentEmailsIndexes.ShouldBe(2);
        var usersLocaleColumns = await Count(connectionString, UsersLocaleColumns);
        usersLocaleColumns.ShouldBe(1);
    }

    [Test]
    public async Task Users_CreatedAtHasDefault_ForExistingRows()
    {
        // Arrange
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);
        await using var factory = new GameOverFactory(connectionString);
        var existing = Guid.NewGuid();
        var later = Guid.NewGuid();
        await MigrateIdentityTo(factory, InitialMigration);
        await Execute(connectionString, InsertUserWithoutCreatedAt, existing);

        // Act
        await RegistrationDatabase.Migrate(factory);
        await Execute(connectionString, InsertUserWithoutCreatedAt, later);

        // Assert
        var existingCreatedAt = await ReadCreatedAt(connectionString, existing);
        existingCreatedAt.ShouldBeLessThan(DateTimeOffset.UtcNow);
        var laterCreatedAt = await ReadCreatedAt(connectionString, later);
        laterCreatedAt.ShouldBe(existingCreatedAt);
        var columnDefault = (string)(await Scalar(connectionString, CreatedAtColumnDefault, null))!;
        columnDefault.ShouldNotContain("now");
    }

    [Test]
    public async Task Repositories_PersistAndReadBack_PendingRegistrationAndSentEmail()
    {
        // Arrange
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);
        await using var factory = new GameOverFactory(connectionString);
        await RegistrationDatabase.Migrate(factory);
        var now = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
        Guid pendingId;

        // Act
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var user = new ParentUser
            {
                Email = "y@example.com",
                UserName = "y@example.com",
                Locale = "fr-FR",
            };
            await scope.ServiceProvider.GetRequiredService<UserManager<ParentUser>>().CreateAsync(user);
            var pending = PendingRegistration.Start(user.Id, "password-hash", "fr-FR", "token-hash", now);
            scope.ServiceProvider.GetRequiredService<IRepository<PendingRegistration>>().Add(pending);
            pendingId = pending.Id;
            await SaveIdentityChanges(scope.ServiceProvider);
        }

        // Assert
        await using var readScope = factory.Services.CreateAsyncScope();
        var stored = await readScope
            .ServiceProvider.GetRequiredService<IReadRepository<PendingRegistration>>()
            .GetById(pendingId, CancellationToken);
        stored.ShouldNotBeNull();
        stored.TokenHash.ShouldBe("token-hash");
        stored.ExpiresAt.ShouldBe(now.AddHours(24));
    }

    private static async Task MigrateIdentityTo(GameOverFactory factory, string migration)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await context.Database.GetService<IMigrator>().MigrateAsync(migration, CancellationToken);
    }

    private static async Task<DateTimeOffset> ReadCreatedAt(string connectionString, Guid id) =>
        new((DateTime)(await Scalar(connectionString, ReadUserCreatedAt, id))!);

    private static async Task Execute(string connectionString, string sql, Guid id)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync(CancellationToken);
    }

    private static async Task<object?> Scalar(string connectionString, string sql, Guid? id)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        if (id is not null)
            command.Parameters.AddWithValue("id", id.Value);
        return await command.ExecuteScalarAsync(CancellationToken);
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
