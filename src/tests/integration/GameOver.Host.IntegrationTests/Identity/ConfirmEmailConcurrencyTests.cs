using System.Net;
using Npgsql;
using static GameOver.Host.IntegrationTests.Identity.VerifyEmailRequests;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class ConfirmEmailConcurrencyTests
{
    private const string Email = "parent@example.com";
    private const string Password = "abcdefgh1";
    private const string TakeAccountLock = "SELECT pg_advisory_xact_lock(hashtextextended(@email, 0))";
    private const string WaitingBackends = """
        SELECT count(*) FROM pg_stat_activity
        WHERE datname = current_database() AND wait_event_type = 'Lock' AND wait_event = 'advisory'
        """;

    private RegistrationDatabase _database = null!;
    private EmailVerificationTestHost _host = null!;

    [SetUp]
    public async Task SetUp()
    {
        _database = await RegistrationDatabase.Create();
        _host = EmailVerificationTestHost.Create(_database);
    }

    [TearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task Confirm_SucceedsOnce_WhenSameTokenPostedConcurrently()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        var token = LastToken(_host);

        // Act
        var bodies = await PostAllWhileAccountIsLocked([token, .. Enumerable.Repeat(token, 9)]);

        // Assert
        bodies.Count(body => body.Contains(VerifiedText, StringComparison.Ordinal)).ShouldBe(1);
        bodies.Count(body => body.Contains(InvalidText, StringComparison.Ordinal)).ShouldBe(9);
        var user = await _database.SingleUser();
        user.EmailConfirmed.ShouldBeTrue();
        var pendingCount = await _database.CountPendingRegistrations();
        pendingCount.ShouldBe(0);
    }

    [Test]
    public async Task Confirm_SucceedsOnce_WhenTwoLinksPostedConcurrently()
    {
        // Arrange
        using var firstRegistration = await _host.Register(Email, Password);
        var first = LastToken(_host);
        using var secondRegistration = await _host.Register(Email, "another-pass-2");
        var second = LastToken(_host);

        // Act
        var bodies = await PostAllWhileAccountIsLocked([first, second]);

        // Assert
        bodies.Count(body => body.Contains(VerifiedText, StringComparison.Ordinal)).ShouldBe(1);
        bodies.Count(body => body.Contains(InvalidText, StringComparison.Ordinal)).ShouldBe(1);
        var pendingCount = await _database.CountPendingRegistrations();
        pendingCount.ShouldBe(0);
        var user = await _database.SingleUser();
        user.EmailConfirmed.ShouldBeTrue();
    }

    // Holds the account lock until every request waits for it, so the confirms always race inside the handler.
    private async Task<string[]> PostAllWhileAccountIsLocked(IReadOnlyList<string> tokens)
    {
        await using var blocker = await Open();
        await using var transaction = await blocker.BeginTransactionAsync(Cancellation);
        await using var take = new NpgsqlCommand(TakeAccountLock, blocker, transaction);
        take.Parameters.AddWithValue("email", Email);
        await take.ExecuteNonQueryAsync(Cancellation);

        var bodies = tokens.Select(token => BodyOfPost(token)).ToList();
        await WaitUntilWaiting(tokens.Count);
        await transaction.RollbackAsync(Cancellation);
        return await Task.WhenAll(bodies);
    }

    private async Task<string> BodyOfPost(string token)
    {
        using var response = await Post(_host.Client, token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync();
    }

    private async Task WaitUntilWaiting(int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var connection = await Open();
        while (await Waiting(connection) < count)
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
    }

    private static async Task<long> Waiting(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(WaitingBackends, connection);
        return (long)(await command.ExecuteScalarAsync(Cancellation))!;
    }

    private async Task<NpgsqlConnection> Open()
    {
        // Every test has its own database: pooled connections would pile up on the shared server.
        var builder = new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Pooling = false };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(Cancellation);
        return connection;
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;
}
