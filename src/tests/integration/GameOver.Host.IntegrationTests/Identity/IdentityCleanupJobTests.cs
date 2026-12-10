using System.Net;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static GameOver.Host.IntegrationTests.Identity.VerifyEmailRequests;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class IdentityCleanupJobTests
{
    private const string Email = "parent@example.com";
    private const string Password = "abcdefgh1";
    private const string SetUserCreatedAt = "UPDATE identity.users SET created_at = @at WHERE email = @email";
    private const string SetLegacyUser = """
        UPDATE identity.users SET password_hash = 'legacy-hash', created_at = '2026-12-08T00:00:00Z'
        WHERE email = @email
        """;
    private const string SetLinkExpiry = """
        UPDATE identity.pending_registrations SET expires_at = @at
        WHERE user_id = (SELECT id FROM identity.users WHERE email = @email)
        """;
    private const string DeletePending = "DELETE FROM identity.pending_registrations";
    private const string UserExists = "SELECT count(*) FROM identity.users WHERE email = @email";
    private const string DeletePendingOf = """
        DELETE FROM identity.pending_registrations
        WHERE user_id = (SELECT id FROM identity.users WHERE email = @email)
        """;
    private const string PendingOfEmail = """
        SELECT count(*) FROM identity.pending_registrations
        WHERE user_id IN (SELECT id FROM identity.users WHERE email = @email)
        """;
    private const string TakeAccountLock = "SELECT pg_advisory_xact_lock(hashtextextended(@email, 0))";
    private const string InsertExternalAccount = """
        INSERT INTO identity.users
            (id, email, user_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
             access_failed_count, created_at)
        VALUES (@id, @email, @email, false, false, false, false, 0, @created_at);
        INSERT INTO identity.user_logins (login_provider, provider_key, user_id)
        VALUES (@issuer, @subject, @id)
        """;
    private const int Iterations = 20;
    private const int RegistrationRounds = 15;

    private RegistrationDatabase _database = null!;
    private EmailVerificationTestHost _host = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [SetUp]
    public async Task SetUp()
    {
        _database = await RegistrationDatabase.Create();
        _host = EmailVerificationTestHost.Create(_database);
    }

    [TearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task Cleanup_DeletesUnverifiedAccount_WhenOlderThanLifetimeAndNoValidLink()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        _host.Time.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));

        // Act
        await RunCleanup();

        // Assert
        var userCount = await _database.CountUsers();
        userCount.ShouldBe(0);
        var pendingCount = await _database.CountPendingRegistrations();
        pendingCount.ShouldBe(0);
    }

    [Test]
    public async Task Cleanup_KeepsUnverifiedAccount_WhenLinkStillValid()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        await Execute(SetUserCreatedAt, ("at", _host.Time.GetUtcNow() - TimeSpan.FromDays(7.1)), ("email", Email));
        await Execute(SetLinkExpiry, ("at", _host.Time.GetUtcNow() + TimeSpan.FromDays(0.5)), ("email", Email));

        // Act
        await RunCleanup();

        // Assert
        var userCount = await _database.CountUsers();
        userCount.ShouldBe(1);
        var pendingCount = await _database.CountPendingRegistrations();
        pendingCount.ShouldBe(1);
    }

    [Test]
    public async Task Cleanup_KeepsVerifiedAccount_WhenOld()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        using var confirmation = await Post(_host.Client, LastToken(_host));
        _host.Time.Advance(TimeSpan.FromDays(30));

        // Act
        await RunCleanup();

        // Assert
        var user = await _database.SingleUser();
        user.EmailConfirmed.ShouldBeTrue();
    }

    [Test]
    public async Task Cleanup_KeepsAccount_WhenItHasExternalLogin()
    {
        // Arrange
        var email = $"{Guid.NewGuid():N}@example.invalid";
        await Execute(
            InsertExternalAccount,
            ("id", Guid.NewGuid()),
            ("email", email),
            ("created_at", _host.Time.GetUtcNow() - TimeSpan.FromDays(8)),
            ("issuer", "https://issuer.test"),
            ("subject", Guid.NewGuid().ToString())
        );

        // Act
        await RunCleanup();

        // Assert
        var exists = await Exists(email);
        exists.ShouldBeTrue();
    }

    [Test]
    public async Task Cleanup_DeletesExpiredPendingRegistrations_AndOldSendLogRows()
    {
        // Arrange
        using var firstRegistration = await _host.Register(Email, Password);
        _host.Time.Advance(TimeSpan.FromDays(2));
        using var secondRegistration = await _host.Register("another@example.com", Password);

        // Act
        await RunCleanup();

        // Assert
        var userCount = await _database.CountUsers();
        userCount.ShouldBe(2);
        var pendingCount = await _database.CountPendingRegistrations();
        pendingCount.ShouldBe(1);
        var sentCount = await _database.CountSentEmails();
        sentCount.ShouldBe(1);
    }

    [Test]
    public async Task Cleanup_DeletesLegacyUnverifiedAccount_WhenOlderThanLifetime()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        await Execute(SetLegacyUser, ("email", Email));
        await Execute(DeletePending);
        _host.Time.SetUtcNow(new DateTimeOffset(2026, 12, 15, 0, 1, 0, TimeSpan.Zero));

        // Act
        await RunCleanup();

        // Assert
        var userCount = await _database.CountUsers();
        userCount.ShouldBe(0);
    }

    [Test]
    public async Task Cleanup_DeletesNothing_WhenRunTwice()
    {
        // Arrange
        using var firstRegistration = await _host.Register(Email, Password);
        _host.Time.Advance(TimeSpan.FromDays(8));
        using var secondRegistration = await _host.Register("another@example.com", Password);
        await RunCleanup();
        var afterFirst = await RowCounts();

        // Act
        await RunCleanup();

        // Assert
        afterFirst.ShouldBe((1L, 1L, 1L));
        var afterSecond = await RowCounts();
        afterSecond.ShouldBe(afterFirst);
    }

    [Test]
    public async Task Cleanup_KeepsExpiredAccount_WhenAccountLockIsHeld()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        _host.Time.Advance(TimeSpan.FromDays(8));
        await using var holder = await Open();
        await using var transaction = await holder.BeginTransactionAsync(Cancellation);
        await using var take = new NpgsqlCommand(TakeAccountLock, holder, transaction);
        take.Parameters.AddWithValue("email", Email);
        await take.ExecuteNonQueryAsync(Cancellation);

        // Act
        await RunCleanup();
        var whileHeld = await _database.CountUsers();
        await transaction.RollbackAsync(Cancellation);
        await RunCleanup();

        // Assert
        whileHeld.ShouldBe(1);
        var userCount = await _database.CountUsers();
        userCount.ShouldBe(0);
    }

    [Test]
    public async Task Register_AlwaysKeepsAccountWithNewLink_WhenCleanupRunsConcurrently()
    {
        // Arrange
        var emails = Enumerable.Range(0, RegistrationRounds).Select(index => $"returning{index}@example.com").ToList();
        foreach (var email in emails)
            await RegisterExpiredLinklessAccount(email);

        // Act
        List<HttpStatusCode> statuses = [];
        foreach (var email in emails)
            statuses.Add(await RaceRegistrationWithCleanup(email));

        // Assert
        statuses.ShouldAllBe(status => status == HttpStatusCode.Accepted);
        foreach (var email in emails)
        {
            var pendingCount = await PendingRegistrationsOf(email);
            pendingCount.ShouldBe(1, email);
        }
    }

    [Test]
    public async Task Confirm_EitherVerifiesOrFindsNothing_WhenCleanupRunsConcurrently()
    {
        // Arrange
        var races = Enumerable
            .Range(0, Iterations)
            .Select(index => new Race($"parent{index}@example.com", LinkIsValid: index % 2 == 0))
            .ToList();
        foreach (var race in races)
            await RegisterOldAccount(race);

        // Act
        List<Outcome> outcomes = [];
        foreach (var race in races)
            outcomes.Add(await RaceConfirmWithCleanup(race));

        // Assert
        foreach (var (race, verified, invalid) in outcomes)
        {
            verified.ShouldBe(race.LinkIsValid, race.Address);
            invalid.ShouldBe(!race.LinkIsValid, race.Address);
            var exists = await Exists(race.Address);
            exists.ShouldBe(race.LinkIsValid, race.Address);
        }
    }

    private async Task RegisterExpiredLinklessAccount(string email)
    {
        using var registration = await _host.Register(email, Password);
        await Execute(SetUserCreatedAt, ("at", _host.Time.GetUtcNow() - TimeSpan.FromDays(8)), ("email", email));
        await Execute(DeletePendingOf, ("email", email));
    }

    private async Task<HttpStatusCode> RaceRegistrationWithCleanup(string email)
    {
        var gate = new TaskCompletionSource();
        var register = Task.Run(async () =>
        {
            await gate.Task;
            using var response = await _host.Register(email, Password);
            return response.StatusCode;
        });
        var cleanup = Task.Run(async () =>
        {
            await gate.Task;
            await RunCleanup();
        });

        gate.SetResult();
        await cleanup;
        return await register;
    }

    private async Task<(long Users, long PendingRegistrations, long SentEmails)> RowCounts() =>
        (await _database.CountUsers(), await _database.CountPendingRegistrations(), await _database.CountSentEmails());

    private async Task<long> PendingRegistrationsOf(string email)
    {
        await using var connection = await Open();
        await using var command = new NpgsqlCommand(PendingOfEmail, connection);
        command.Parameters.AddWithValue("email", email);
        return (long)(await command.ExecuteScalarAsync(Cancellation))!;
    }

    // Older than the account lifetime; the link either still has time left or ran out an hour ago.
    private async Task RegisterOldAccount(Race race)
    {
        using var registration = await _host.Register(race.Address, Password);
        await Execute(SetUserCreatedAt, ("at", _host.Time.GetUtcNow() - TimeSpan.FromDays(8)), ("email", race.Address));
        var expiry = _host.Time.GetUtcNow() + TimeSpan.FromHours(race.LinkIsValid ? 1 : -1);
        await Execute(SetLinkExpiry, ("at", expiry), ("email", race.Address));
    }

    private async Task<Outcome> RaceConfirmWithCleanup(Race race)
    {
        var token = TokenOf(_host.Emails.Verifications.Single(sent => sent.To == race.Address).Link);
        var gate = new TaskCompletionSource();
        var confirm = Task.Run(async () =>
        {
            await gate.Task;
            using var response = await Post(_host.Client, token);
            return new Outcome(race, await IsVerified(response), await IsInvalid(response));
        });
        var cleanup = Task.Run(async () =>
        {
            await gate.Task;
            await RunCleanup();
        });

        gate.SetResult();
        await cleanup;
        return await confirm;
    }

    private async Task RunCleanup()
    {
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        foreach (var job in scope.ServiceProvider.GetServices<ICleanupJob>())
            await job.Run(Cancellation);
    }

    private async Task<bool> Exists(string email)
    {
        await using var connection = await Open();
        await using var command = new NpgsqlCommand(UserExists, connection);
        command.Parameters.AddWithValue("email", email);
        return (long)(await command.ExecuteScalarAsync(Cancellation))! > 0;
    }

    private async Task Execute(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await Open();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);

        await command.ExecuteNonQueryAsync(Cancellation);
    }

    private async Task<NpgsqlConnection> Open()
    {
        // Every test has its own database: pooled connections would pile up on the shared server.
        var builder = new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Pooling = false };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(Cancellation);
        return connection;
    }

    private sealed record Race(string Address, bool LinkIsValid);

    private sealed record Outcome(Race Race, bool Verified, bool Invalid);
}
