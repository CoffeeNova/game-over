using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Domain.Pairing;
using GameOver.Devices.Infrastructure.Data;
using GameOver.Host.IntegrationTests.Identity.Devices;
using GameOver.Host.IntegrationTests.Migrations;
using GameOver.Identity.Application.IdentityProvider;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class ExpiredPairingsCleanupJobTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
    private readonly FakeMachineIdentityProvider _provider = new();
    private GameOverFactory? _factory;
    private string _connectionString = string.Empty;
    private int _nextCode;

    // One more than the job's batch size of 1000, so the delete loop must repeat.
    private const int BacklogSize = 1001;

    // One more than the compensation's batch size of 200, so it must read a second page.
    private const int CompensationBacklogSize = 201;

    // Values that cannot appear in a log by chance.
    private const string MarkerOsVersion = "Windows Marker 7319";
    private const string MarkerClientVersion = "7319.4826.9157";
    private const string MarkerDeviceName = "Marker laptop";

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

    // A row left unreleased by one test must not use up the provider failure of another.
    [TearDown]
    public void ResetProvider()
    {
        _provider.FailNextDeactivates = 0;
        _provider.Users.Clear();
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

    [Test]
    public async Task Run_AbandonsEveryClaim_WhenBacklogExceedsOneBatch()
    {
        // Arrange
        var claims = Many(() => Claimed(_now - PairingRequest.CompletionWindow));
        await Insert(claims);

        // Act
        await RunCleanup();

        // Assert
        var stored = await List(claims);
        stored.Count.ShouldBe(CompensationBacklogSize);
        stored.ShouldAllBe(pairing => pairing.AbandonedAt == _now);
    }

    [Test]
    public async Task Run_ReleasesEveryIdentity_WhenBacklogExceedsOneBatch()
    {
        // Arrange
        var abandoned = Many(Abandoned);
        await Insert(abandoned);

        // Act
        await RunCleanup();

        // Assert
        var stored = await List(abandoned);
        stored.Count.ShouldBe(CompensationBacklogSize);
        stored.ShouldAllBe(pairing => pairing.IdentityReleasedAt == _now);
    }

    [Test]
    public async Task Run_DeletesExpiredAndThrows_WhenReleaseFails()
    {
        // Arrange
        var failing = Abandoned();
        var expired = Unconfirmed(_now.AddHours(-2));
        await Insert([failing, expired]);
        FailRelease(failing);
        Logs.Clear();

        // Act
        var run = RunCleanup;

        // Assert
        var failure = await Should.ThrowAsync<InvalidOperationException>(run);
        failure.Message.ShouldBe("Compensation failed for 1 pairings.");
        var stored = await List([failing, expired]);
        stored.ShouldHaveSingleItem().Id.ShouldBe(failing.Id);
        stored[0].IdentityReleasedAt.ShouldBeNull();
        Logs.GetSnapshot().ShouldContain(record => IsBacklogWarning(record));
    }

    [Test]
    public async Task Run_LogsNoPersonalData_WhenReleaseFails()
    {
        // Arrange
        var failing = Marked("ZXWVTSRQ");
        failing.Abandon(_now - PairingRequest.CompletionWindow).Value.ShouldBeOfType<PairingRequest>();
        var lapsed = Marked("ZXWVTSRP");
        await Insert([failing, lapsed]);
        FailRelease(failing);
        Logs.Clear();

        // Act
        await Should.ThrowAsync<InvalidOperationException>(RunCleanup);

        // Assert
        var texts = Logs.GetSnapshot().SelectMany(LogCapture.Texts).ToList();
        texts.ShouldContain(text => text.Contains(failing.Id.ToString(), StringComparison.Ordinal));
        var keyLine = StoredPairings.PublicKey.Split('\n')[1].Trim();
        string[] personal = ["ZXWVTSR", MarkerOsVersion, MarkerClientVersion, MarkerDeviceName, keyLine];
        texts.ShouldNotContain(text => personal.Any(value => text.Contains(value, StringComparison.Ordinal)));
    }

    private static PairingRequest[] Many(Func<PairingRequest> create) =>
        [.. Enumerable.Range(0, CompensationBacklogSize).Select(_ => create())];

    private PairingRequest Abandoned()
    {
        var pairing = Claimed(_now.AddMinutes(-30));
        return pairing.Abandon(_now - PairingRequest.CompletionWindow).Value.ShouldBeOfType<PairingRequest>();
    }

    private static PairingRequest Marked(string code)
    {
        var claimedAt = _now.AddMinutes(-30);
        var pairing = StoredPairings.Create(code, claimedAt, MarkerOsVersion, MarkerClientVersion);
        return pairing
            .Claim(Guid.NewGuid(), Guid.NewGuid(), MarkerDeviceName, Guid.NewGuid(), claimedAt)
            .Value.ShouldBeOfType<PairingRequest>();
    }

    // The provider is asked to deactivate only a device it has a user for.
    private void FailRelease(PairingRequest pairing)
    {
        var deviceId = pairing.DeviceId.ShouldNotBeNull();
        _provider.Users[deviceId] = new FakeMachineUser(FakeMachineIdentityProvider.Subject(deviceId));
        _provider.FailNextDeactivates = 1;
    }

    private static bool IsBacklogWarning(FakeLogRecord record) =>
        record.Level == LogLevel.Warning && record.GetStructuredStateValue("PairingCount") is not null;

    private PairingRequest Claimed(DateTimeOffset confirmedAt)
    {
        var pairing = Create(confirmedAt.AddMinutes(-1));
        pairing.Claim(Guid.NewGuid(), Guid.NewGuid(), "PC", Guid.NewGuid(), confirmedAt);
        return pairing;
    }

    private void ConfigureServices(IServiceCollection services) =>
        services
            .AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging())
            .AddSingleton<TimeProvider>(new FakeTimeProvider(_now))
            .AddSingleton<IMachineIdentities>(_provider);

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

    private FakeLogCollector Logs => _factory.ShouldNotBeNull().Services.GetRequiredService<FakeLogCollector>();

    private AsyncServiceScope CreateScope() => _factory.ShouldNotBeNull().Services.CreateAsyncScope();

    private Task Insert(PairingRequest[] pairings) =>
        StoredPairings.Save(_factory.ShouldNotBeNull().Services, pairings);

    private Task RunCleanup() => CleanupJobs.Run(_factory.ShouldNotBeNull().Services, "devices-pairings");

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

    private async Task<List<PairingRequest>> List(PairingRequest[] pairings)
    {
        await using var scope = CreateScope();
        var ids = pairings.Select(pairing => pairing.Id).ToArray();
        return await scope
            .ServiceProvider.GetRequiredService<DevicesDbContext>()
            .Set<PairingRequest>()
            .AsNoTracking()
            .Where(pairing => ids.Contains(pairing.Id))
            .ToListAsync(CancellationToken);
    }

    private async Task<PairingRequest?> Find(Guid pairingId)
    {
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<PairingRequest>>();
        return await repository.GetById(pairingId, CancellationToken);
    }
}
