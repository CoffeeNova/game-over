using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Domain.Pairing;
using GameOver.Host.IntegrationTests.Identity.Devices;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Identity.Application.IdentityProvider;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class ExpiredPairingsCleanupJobTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
    private GameOverFactory? _factory;
    private string _connectionString = string.Empty;
    private int _nextCode;

    // One more than the job's batch size of 1000, so the delete loop must repeat.
    private const int BacklogSize = 1001;

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var database = await MigratedDatabase.Create();
        _connectionString = database.ConnectionString;
        _factory = new GameOverFactory(_connectionString, ConfigureServices);
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        if (_factory is not null)
            await _factory.DisposeAsync();
    }

    [Test]
    public async Task Run_DeletesUnconfirmedPairing_WhenExpiredMoreThanOneHourAgo()
    {
        // Arrange
        var pairing = Unconfirmed(_now.AddHours(-1).AddSeconds(-1));
        await Insert([pairing]);

        // Act
        await RunCleanup();

        // Assert
        var stored = await Find(pairing.Id);
        stored.ShouldBeNull();
    }

    [Test]
    public async Task Run_KeepsUnconfirmedPairing_WhenExpiredLessThanOneHourAgo()
    {
        // Arrange
        var pairing = Unconfirmed(_now.AddHours(-1).AddSeconds(1));
        await Insert([pairing]);

        // Act
        await RunCleanup();

        // Assert
        var stored = await Find(pairing.Id);
        stored.ShouldNotBeNull();
    }

    [Test]
    public async Task Run_KeepsPendingPairing_WhenNotExpired()
    {
        // Arrange
        var pairing = Unconfirmed(_now.AddMinutes(1));
        await Insert([pairing]);

        // Act
        await RunCleanup();

        // Assert
        var stored = await Find(pairing.Id);
        stored.ShouldNotBeNull();
    }

    [Test]
    public async Task Run_DeletesConfirmedPairing_WhenConfirmedMoreThan24HoursAgo()
    {
        // Arrange
        var pairing = Confirmed(_now.AddHours(-24).AddSeconds(-1));
        await Insert([pairing]);

        // Act
        await RunCleanup();

        // Assert
        var stored = await Find(pairing.Id);
        stored.ShouldBeNull();
    }

    [Test]
    public async Task Run_KeepsConfirmedPairing_WhenConfirmedLessThan24HoursAgo()
    {
        // Arrange
        var pairing = Confirmed(_now.AddHours(-24).AddSeconds(1));
        await Insert([pairing]);

        // Act
        await RunCleanup();

        // Assert
        var stored = await Find(pairing.Id);
        stored.ShouldNotBeNull();
    }

    [Test]
    public async Task Run_DeletesUnconfirmedPairing_WhenExpiredExactlyOneHourAgo()
    {
        // Arrange
        var pairing = Unconfirmed(_now.AddHours(-1));
        await Insert([pairing]);

        // Act
        await RunCleanup();

        // Assert
        var stored = await Find(pairing.Id);
        stored.ShouldBeNull();
    }

    [Test]
    public async Task Run_DeletesConfirmedPairing_WhenConfirmedExactly24HoursAgo()
    {
        // Arrange
        var pairing = Confirmed(_now.AddHours(-24));
        await Insert([pairing]);

        // Act
        await RunCleanup();

        // Assert
        var stored = await Find(pairing.Id);
        stored.ShouldBeNull();
    }

    [Test]
    public async Task Run_IsIdempotent_WhenRunTwice()
    {
        // Arrange
        var deleted = Unconfirmed(_now.AddHours(-2));
        var kept = Unconfirmed(_now.AddMinutes(1));
        await Insert([deleted, kept]);
        await RunCleanup();

        // Act
        await RunCleanup();

        // Assert
        var deletedRow = await Find(deleted.Id);
        var keptRow = await Find(kept.Id);
        deletedRow.ShouldBeNull();
        keptRow.ShouldNotBeNull();
    }

    [Test]
    public async Task Run_DeletesEveryExpiredPairing_WhenBacklogExceedsOneBatch()
    {
        // Arrange
        var backlog = Enumerable.Range(0, BacklogSize).Select(_ => Unconfirmed(_now.AddHours(-2))).ToArray();
        await Insert(backlog);

        // Act
        await RunCleanup();

        // Assert
        var remaining = await CountExisting(backlog);
        remaining.ShouldBe(0);
    }

    [Test]
    public async Task Run_AbandonsButKeepsPairing_WhenClaimLapsed()
    {
        // Arrange
        var pairing = Claimed(_now - PairingRequest.CompletionWindow);
        await Insert([pairing]);

        // Act
        await RunCleanup();

        // Assert
        var stored = await Find(pairing.Id);
        stored.ShouldNotBeNull().AbandonedAt.ShouldBe(_now);
        stored.IdentityReleasedAt.ShouldBeNull();
    }

    [Test]
    public async Task Run_KeepsClaimedPairing_WhenClaimIsWithinWindow()
    {
        // Arrange
        var pairing = Claimed(_now.AddSeconds(1) - PairingRequest.CompletionWindow);
        await Insert([pairing]);

        // Act
        await RunCleanup();

        // Assert
        var stored = await Find(pairing.Id);
        stored.ShouldNotBeNull().AbandonedAt.ShouldBeNull();
    }

    [Test]
    public async Task Run_ReleasesIdentityAndKeepsPairing_WhenAbandonedLongAgo()
    {
        // Arrange
        var pairing = Claimed(_now.AddDays(-2));
        pairing.Abandon(_now - PairingRequest.CompletionWindow).Value.ShouldBeOfType<PairingRequest>();
        await Insert([pairing]);

        // Act
        await RunCleanup();

        // Assert
        var stored = await Find(pairing.Id);
        stored.ShouldNotBeNull().IdentityReleasedAt.ShouldBe(_now);
    }

    [Test]
    public async Task Run_DeletesPairing_WhenIdentityReleasedMoreThanOneHourAgo()
    {
        // Arrange
        var pairing = Claimed(_now.AddDays(-2));
        pairing.Abandon(_now.AddDays(-1)).Value.ShouldBeOfType<PairingRequest>();
        pairing.ReleaseIdentity(_now.AddHours(-1)).Value.ShouldBeOfType<PairingRequest>();
        await Insert([pairing]);

        // Act
        await RunCleanup();

        // Assert
        var stored = await Find(pairing.Id);
        stored.ShouldBeNull();
    }

    private PairingRequest Claimed(DateTimeOffset confirmedAt)
    {
        var pairing = Create(confirmedAt.AddMinutes(-1));
        pairing.Claim(Guid.NewGuid(), Guid.NewGuid(), "PC", Guid.NewGuid(), confirmedAt);
        return pairing;
    }

    private static void ConfigureServices(IServiceCollection services) =>
        services
            .AddSingleton<TimeProvider>(new FakeTimeProvider(_now))
            .AddSingleton<IMachineIdentities>(new FakeMachineIdentityProvider());

    private PairingRequest Unconfirmed(DateTimeOffset expiresAt) => Create(expiresAt - PairingRequest.Lifetime);

    private PairingRequest Confirmed(DateTimeOffset confirmedAt)
    {
        var pairing = Create(confirmedAt.AddMinutes(-1));
        pairing.Claim(Guid.NewGuid(), Guid.NewGuid(), "PC", Guid.NewGuid(), confirmedAt);
        return pairing.Complete(confirmedAt).Value.ShouldBeOfType<PairingRequest>();
    }

    private PairingRequest Create(DateTimeOffset startedAt)
    {
        var characters = string.Create(UserCode.Length, _nextCode++, WriteCode);
        return StoredPairings.Create(characters, startedAt);
    }

    private static void WriteCode(Span<char> characters, int index)
    {
        for (var position = 0; position < characters.Length; position++)
        {
            characters[position] = UserCode.Alphabet[index % UserCode.Alphabet.Length];
            index /= UserCode.Alphabet.Length;
        }
    }

    private AsyncServiceScope CreateScope() => _factory.ShouldNotBeNull().Services.CreateAsyncScope();

    private Task Insert(PairingRequest[] pairings) =>
        StoredPairings.Save(_factory.ShouldNotBeNull().Services, pairings);

    private async Task RunCleanup()
    {
        await using var scope = CreateScope();
        var job = scope
            .ServiceProvider.GetServices<ICleanupJob>()
            .SingleOrDefault(job => job.Name == "devices-pairings");
        await job.ShouldNotBeNull("Devices must register the pairing cleanup job.").Run(CancellationToken);
    }

    private async Task<int> CountExisting(PairingRequest[] pairings)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(CancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM devices.pairings WHERE id = ANY(@ids)",
            connection
        );
        command.Parameters.AddWithValue("ids", pairings.Select(pairing => pairing.Id).ToArray());
        var count = await command.ExecuteScalarAsync(CancellationToken);
        return (int)count.ShouldBeOfType<long>();
    }

    private async Task<PairingRequest?> Find(Guid pairingId)
    {
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<PairingRequest>>();
        return await repository.GetById(pairingId, CancellationToken);
    }
}
