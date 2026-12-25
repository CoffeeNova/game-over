using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application;
using GameOver.Devices.Domain.Devices;
using GameOver.Devices.Domain.Pairing;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class PairingPersistenceTests
{
    private static readonly DateTimeOffset _startedAt = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _confirmedAt = _startedAt.AddMinutes(1);

    private GameOverFactory? Factory { get; set; }

    private string ConnectionString { get; set; } = string.Empty;

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var database = await MigratedDatabase.Create();
        ConnectionString = database.ConnectionString;
        Factory = new GameOverFactory(database.ConnectionString);
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        if (Factory is not null)
            await Factory.DisposeAsync();
    }

    [Test]
    public async Task SaveChanges_RefusesSecondConfirm_WhenTwoContextsConfirmSamePairing()
    {
        // Arrange
        var pairing = Create("BCDFGHJK");
        await Insert(pairing);
        await using var firstScope = CreateScope();
        await using var secondScope = CreateScope();
        var first = await Load(firstScope, pairing.Id);
        var second = await Load(secondScope, pairing.Id);
        var firstDeviceId = Guid.NewGuid();
        var secondUnitOfWork = UnitOfWork(secondScope);

        // Act
        Confirm(first, firstDeviceId);
        Confirm(second, Guid.NewGuid());
        await UnitOfWork(firstScope).SaveChanges(CancellationToken);
        var saveSecond = () => secondUnitOfWork.SaveChanges(CancellationToken);

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(saveSecond);
        await AssertStoredConfirmation(pairing.Id, firstDeviceId);
    }

    [Test]
    public async Task SaveChanges_RefusesPairing_WhenDeviceIdIsTaken()
    {
        // Arrange
        var deviceId = Guid.NewGuid();
        var first = Create("LMNPQRST");
        var second = Create("VWXZBCDF");
        Confirm(first, deviceId);
        Confirm(second, deviceId);
        await Insert(first);

        // Act
        var insert = () => Insert(second);

        // Assert
        await AssertUniqueViolation(insert, "ix_pairings_device_id");
    }

    [Test]
    public async Task SaveChanges_RefusesPairing_WhenUserCodeIsTaken()
    {
        // Arrange
        const string RepeatedCode = "GHJKLMNP";
        await Insert(Create(RepeatedCode));
        var second = Create(RepeatedCode);

        // Act
        var insert = () => Insert(second);

        // Assert
        await AssertUniqueViolation(insert, "ix_pairings_user_code");
    }

    [Test]
    public async Task Commit_PersistsConfirmationFields_WhenClaimCompleted()
    {
        // Arrange
        var pairing = Create("QRSTVWXZ");
        await Insert(pairing);
        await using var scope = CreateScope();
        var loaded = await Load(scope, pairing.Id);
        var deviceId = Guid.NewGuid();
        var familyId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        loaded.Claim(deviceId, familyId, "Misha's PC", parentId, _confirmedAt);
        loaded.RecordAttempt(_confirmedAt);

        // Act
        var first = await Commits(scope).Commit(CancellationToken);
        var claimed = await ReadColumns(pairing.Id);
        loaded.Complete(_confirmedAt);
        var second = await Commits(scope).Commit(CancellationToken);
        var completed = await ReadColumns(pairing.Id);

        // Assert
        first.Value.ShouldBeOfType<ChangesCommitted>();
        second.Value.ShouldBeOfType<ChangesCommitted>();
        claimed.ShouldBe((familyId, "Misha's PC", parentId, 1, null));
        completed.ShouldBe((familyId, null, parentId, 1, _confirmedAt));
    }

    [Test]
    public async Task Commit_ReturnsConflict_WhenAnotherContextClaimedFirst()
    {
        // Arrange
        var pairing = Create("CDFGHJKL");
        await Insert(pairing);
        await using var firstScope = CreateScope();
        await using var secondScope = CreateScope();
        var first = await Load(firstScope, pairing.Id);
        var second = await Load(secondScope, pairing.Id);
        Confirm(first, Guid.NewGuid());
        Confirm(second, Guid.NewGuid());

        // Act
        var firstResult = await Commits(firstScope).Commit(CancellationToken);
        var secondResult = await Commits(secondScope).Commit(CancellationToken);

        // Assert
        firstResult.Value.ShouldBeOfType<ChangesCommitted>();
        secondResult.Value.ShouldBeOfType<ConflictError>();
    }

    [Test]
    public async Task Commit_KeepsAttempt_WhenLaterDeviceCommitFails()
    {
        // Arrange
        var pairing = Create("MNPQRSTV");
        await Insert(pairing);
        var existing = RegisteredDevices.Create(Guid.NewGuid());
        await RegisteredDevices.Save(Factory.ShouldNotBeNull().Services, existing);
        var familyId = Guid.NewGuid();
        await using var scope = CreateScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [familyId]);
        var loaded = await Load(scope, pairing.Id);
        var duplicate = Device
            .Create(existing.Id, familyId, "PC", DevicePlatform.Windows, "Windows 11", "1.2.3")
            .Value.ShouldBeOfType<Device>();
        loaded.Claim(Guid.NewGuid(), duplicate.FamilyId, "PC", Guid.NewGuid(), _confirmedAt);
        loaded.RecordAttempt(_confirmedAt);
        var committed = await Commits(scope).Commit(CancellationToken);
        committed.Value.ShouldBeOfType<ChangesCommitted>();
        scope.ServiceProvider.GetRequiredService<IRepository<Device>>().Add(duplicate);
        var reloaded = await Load(scope, pairing.Id);
        reloaded.Complete(_confirmedAt);

        // Act
        var failing = Commits(scope).Commit(CancellationToken);
        await Should.ThrowAsync<DbUpdateException>(failing);
        var afterFailure = await Load(scope, pairing.Id);
        afterFailure.Abandon(_confirmedAt);
        var abandon = await Commits(scope).Commit(CancellationToken);

        // Assert
        abandon.Value.ShouldBeOfType<ChangesCommitted>();
        var stored = await ReadRow(pairing.Id);
        stored.Attempts.ShouldBe(1);
        stored.AbandonedAt.ShouldNotBeNull();
        stored.DeviceRows.ShouldBe(0);
    }

    private async Task<(
        Guid? FamilyId,
        string? Name,
        Guid? ClaimedBy,
        int Attempts,
        DateTimeOffset? CompletedAt
    )> ReadColumns(Guid pairingId)
    {
        await using var connection = await OpenConnection();
        await using var command = new NpgsqlCommand(
            "SELECT family_id, device_name, claimed_by, completion_attempts, completed_at FROM devices.pairings WHERE id = @id",
            connection
        );
        command.Parameters.AddWithValue("id", pairingId);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken);
        var hasRow = await reader.ReadAsync(CancellationToken);
        hasRow.ShouldBeTrue();
        return (
            reader.GetFieldValue<Guid?>(0),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.GetFieldValue<Guid?>(2),
            reader.GetInt32(3),
            reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4)
        );
    }

    private async Task<(int Attempts, DateTimeOffset? AbandonedAt, long DeviceRows)> ReadRow(Guid pairingId)
    {
        await using var connection = await OpenConnection();
        await using var command = new NpgsqlCommand(
            """
            SELECT p.completion_attempts, p.abandoned_at, (SELECT count(*) FROM devices.devices WHERE id = p.device_id)
            FROM devices.pairings p WHERE p.id = @id
            """,
            connection
        );
        command.Parameters.AddWithValue("id", pairingId);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken);
        var hasRow = await reader.ReadAsync(CancellationToken);
        hasRow.ShouldBeTrue();
        return (
            reader.GetInt32(0),
            reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1),
            reader.GetInt64(2)
        );
    }

    private async Task<NpgsqlConnection> OpenConnection()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(CancellationToken);
        return connection;
    }

    private static IModuleCommits Commits(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredKeyedService<IModuleCommits>(DevicesModule.Key);

    private static PairingRequest Create(string code) => StoredPairings.Create(code, _startedAt);

    private static void Confirm(PairingRequest pairing, Guid deviceId) =>
        pairing
            .Claim(deviceId, Guid.NewGuid(), "PC", Guid.NewGuid(), _confirmedAt)
            .Value.ShouldBeOfType<PairingRequest>();

    private AsyncServiceScope CreateScope() => Factory.ShouldNotBeNull().Services.CreateAsyncScope();

    private Task Insert(PairingRequest pairing) => StoredPairings.Save(Factory.ShouldNotBeNull().Services, pairing);

    private static IRepository<PairingRequest> Repository(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetService<IRepository<PairingRequest>>().ShouldNotBeNull();

    private static async Task<PairingRequest> Load(AsyncServiceScope scope, Guid pairingId)
    {
        var pairing = await Repository(scope).GetById(pairingId, CancellationToken);
        return pairing.ShouldNotBeNull();
    }

    private static IUnitOfWork UnitOfWork(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key);

    private async Task AssertStoredConfirmation(Guid pairingId, Guid deviceId)
    {
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<PairingRequest>>();
        var pairing = await repository.GetById(pairingId, CancellationToken);
        pairing.ShouldNotBeNull();
        pairing.DeviceId.ShouldBe(deviceId);
        pairing.ConfirmedAt.ShouldBe(_confirmedAt);
    }

    private static async Task AssertUniqueViolation(Func<Task> save, string indexName)
    {
        var exception = await Should.ThrowAsync<DbUpdateException>(save);
        var postgres = exception.InnerException.ShouldBeOfType<PostgresException>();
        postgres.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
        postgres.ConstraintName.ShouldBe(indexName);
    }
}
