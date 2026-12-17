using System.Data.Common;
using System.Security.Cryptography;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Pairing.Compensation;
using GameOver.Devices.Domain.Pairing;
using GameOver.Devices.Infrastructure.Data;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class PairingPersistenceTests
{
    private static readonly DateTimeOffset _startedAt = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _claimedAt = _startedAt.AddMinutes(1);
    private readonly PairingWriteProbe _writeProbe = new();
    private string? _publicKey;
    private string? _connectionString;

    private GameOverFactory? Factory { get; set; }

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var database = await MigratedDatabase.Create();
        _connectionString = database.ConnectionString;
        Factory = new GameOverFactory(
            database.ConnectionString,
            services => services.ConfigureDbContext<DevicesDbContext>(options => options.AddInterceptors(_writeProbe))
        );
        using var rsa = RSA.Create(2048);
        _publicKey = rsa.ExportSubjectPublicKeyInfoPem();
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        if (Factory is not null)
            await Factory.DisposeAsync();
    }

    [Test]
    public async Task SaveChanges_RefusesSecondClaim_WhenTwoContextsClaimSamePairing()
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
        Claim(first, firstDeviceId);
        Claim(second, Guid.NewGuid());
        await UnitOfWork(firstScope).SaveChanges(CancellationToken);
        var saveSecond = () => secondUnitOfWork.SaveChanges(CancellationToken);

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(saveSecond);
        await AssertStoredClaim(pairing.Id, firstDeviceId);
    }

    [Test]
    public async Task SaveChanges_RefusesPairing_WhenDeviceIdIsTaken()
    {
        // Arrange
        var deviceId = Guid.NewGuid();
        var first = Create("LMNPQRST");
        var second = Create("VWXZBCDF");
        Claim(first, deviceId);
        Claim(second, deviceId);
        await Insert(first);

        // Act
        var insert = () => Insert(second);

        // Assert
        await AssertUniqueViolation(insert, "ix_pairings_device_id");
    }

    [Test]
    public async Task SaveChanges_RejectsOneTransition_WhenCompleteAndAbandonRace()
    {
        // Arrange
        var pairing = Create("QRSTVWXZ");
        Claim(pairing, Guid.NewGuid());
        await Insert(pairing);
        await using var completedScope = CreateScope();
        await using var failedScope = CreateScope();
        var completed = await Load(completedScope, pairing.Id);
        var failed = await Load(failedScope, pairing.Id);
        completed.Complete(_claimedAt.AddSeconds(1)).Value.ShouldBeOfType<Pairing>();
        failed.Abandon(_claimedAt.AddSeconds(1)).Value.ShouldBeOfType<Pairing>();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        var completeSave = SaveAfterGate(UnitOfWork(completedScope), gate.Task);
        var abandonSave = SaveAfterGate(UnitOfWork(failedScope), gate.Task);
        gate.SetResult();
        var outcomes = await Task.WhenAll(completeSave, abandonSave);

        // Assert
        outcomes.Count(success => success).ShouldBe(1);
        await using var verifyScope = CreateScope();
        var stored = await Load(verifyScope, pairing.Id);
        (stored.CompletedAt.HasValue ^ stored.FailedAt.HasValue).ShouldBeTrue();
    }

    [Test]
    public async Task Abandon_CommitsFailure_WhenCallerHasStaleTrackedPairing()
    {
        // Arrange
        var pairing = Create("QRSTVWXL");
        var deviceId = Guid.NewGuid();
        Claim(pairing, deviceId);
        await Insert(pairing);
        await using var scope = CreateScope();
        var stale = await Load(scope, pairing.Id);
        var attempts = scope.ServiceProvider.GetRequiredService<IPairingCompensationAttempts>();

        // Act
        var result = await attempts.Abandon(pairing.Id, CancellationToken);

        // Assert
        result.Value.ShouldBeOfType<PairingFailedForCompensation>().DeviceId.ShouldBe(deviceId);
        stale.FailedAt.ShouldBeNull();
        await using var verifyScope = CreateScope();
        var stored = await Load(verifyScope, pairing.Id);
        stored.FailedAt.ShouldNotBeNull();
        stored.CompletedAt.ShouldBeNull();
    }

    [Test]
    public async Task Abandon_LeavesPairingCompleted_WhenCompletionWasCommitted()
    {
        // Arrange
        var pairing = Create("QRSTVWXK");
        Claim(pairing, Guid.NewGuid());
        pairing.Complete(_claimedAt.AddSeconds(1)).Value.ShouldBeOfType<Pairing>();
        await Insert(pairing);
        await using var scope = CreateScope();
        var attempts = scope.ServiceProvider.GetRequiredService<IPairingCompensationAttempts>();

        // Act
        var result = await attempts.Abandon(pairing.Id, CancellationToken);

        // Assert
        result.Value.ShouldBeOfType<PairingAlreadyCompleted>();
        await using var verifyScope = CreateScope();
        var stored = await Load(verifyScope, pairing.Id);
        stored.CompletedAt.ShouldNotBeNull();
        stored.FailedAt.ShouldBeNull();
    }

    [Test]
    public async Task TryAbandon_ReturnsBusy_WhenPairingRowIsLocked()
    {
        // Arrange
        var pairing = Create("QRSTVWXM");
        Claim(pairing, Guid.NewGuid());
        await Insert(pairing);
        await using var connection = new NpgsqlConnection(_connectionString.ShouldNotBeNull());
        await connection.OpenAsync(CancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(CancellationToken);
        await LockRow(connection, transaction, pairing.Id);
        await using var scope = CreateScope();
        var attempts = scope.ServiceProvider.GetRequiredService<IPairingCompensationAttempts>();

        // Act
        var result = await attempts
            .TryAbandon(pairing.Id, CancellationToken)
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(2), CancellationToken);

        // Assert
        result.Value.ShouldBeOfType<PairingAbandonmentBusy>();
    }

    [Test]
    public async Task Abandon_ReturnsTimeout_WhenPairingRowRemainsLocked()
    {
        // Arrange
        var pairing = Create("QRSTVWXN");
        Claim(pairing, Guid.NewGuid());
        await Insert(pairing);
        await using var connection = new NpgsqlConnection(_connectionString.ShouldNotBeNull());
        await connection.OpenAsync(CancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(CancellationToken);
        await LockRow(connection, transaction, pairing.Id);
        await using var scope = CreateScope();
        var attempts = scope.ServiceProvider.GetRequiredService<IPairingCompensationAttempts>();

        // Act
        var result = await attempts
            .Abandon(pairing.Id, CancellationToken)
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(8), CancellationToken);

        // Assert
        result.Value.ShouldBeOfType<PairingAbandonmentTimedOut>();
    }

    [Test]
    public async Task Abandon_WritesOnce_WhenTwentyAttemptsRunConcurrently()
    {
        // Arrange
        var pairing = Create("QRSTVWXP");
        Claim(pairing, Guid.NewGuid());
        await Insert(pairing);
        await using var scope = CreateScope();
        var attempts = scope.ServiceProvider.GetRequiredService<IPairingCompensationAttempts>();
        _writeProbe.Start();

        // Act
        PairingAbandonmentResult[] results;
        try
        {
            results = await Task.WhenAll(
                Enumerable.Range(0, 20).Select(_ => attempts.Abandon(pairing.Id, CancellationToken).AsTask())
            );
        }
        finally
        {
            _writeProbe.Stop();
        }

        // Assert
        results.ShouldAllBe(result => result.Value is PairingFailedForCompensation);
        _writeProbe.Writes.ShouldBe(1);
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

    private Pairing Create(string code) =>
        Pairing
            .Start(UserCode.From(code), _publicKey.ShouldNotBeNull(), "Windows 11", "1.2.3", _startedAt)
            .Value.ShouldBeOfType<Pairing>();

    private static void Claim(Pairing pairing, Guid deviceId) =>
        pairing.Claim(deviceId, _claimedAt).Value.ShouldBeOfType<Pairing>();

    private AsyncServiceScope CreateScope() => Factory.ShouldNotBeNull().Services.CreateAsyncScope();

    private async Task Insert(Pairing pairing)
    {
        await using var scope = CreateScope();
        Repository(scope).Add(pairing);
        await UnitOfWork(scope).SaveChanges(CancellationToken);
    }

    private static IRepository<Pairing> Repository(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetService<IRepository<Pairing>>().ShouldNotBeNull();

    private static async Task<Pairing> Load(AsyncServiceScope scope, Guid pairingId)
    {
        var pairing = await Repository(scope).GetById(pairingId, CancellationToken);
        return pairing.ShouldNotBeNull();
    }

    private static IUnitOfWork UnitOfWork(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key);

    private static async Task LockRow(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid pairingId)
    {
        await using var command = new NpgsqlCommand(
            "SELECT id FROM devices.pairings WHERE id = @id FOR UPDATE",
            connection,
            transaction
        );
        command.Parameters.AddWithValue("id", pairingId);
        var locked = await command.ExecuteScalarAsync(CancellationToken);
        locked.ShouldBe(pairingId);
    }

    private static async Task<bool> SaveAfterGate(IUnitOfWork unitOfWork, Task gate)
    {
        await gate;
        try
        {
            await unitOfWork.SaveChanges(CancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            TestContext.Progress.WriteLine("Expected concurrent transition conflict.");
            return false;
        }
    }

    private async Task AssertStoredClaim(Guid pairingId, Guid deviceId)
    {
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<Pairing>>();
        var pairing = await repository.GetById(pairingId, CancellationToken);
        pairing.ShouldNotBeNull();
        pairing.DeviceId.ShouldBe(deviceId);
        pairing.ClaimedAt.ShouldBe(_claimedAt);
    }

    private static async Task AssertUniqueViolation(Func<Task> save, string indexName)
    {
        var exception = await Should.ThrowAsync<DbUpdateException>(save);
        var postgres = exception.InnerException.ShouldBeOfType<PostgresException>();
        postgres.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
        postgres.ConstraintName.ShouldBe(indexName);
    }

    private sealed class PairingWriteProbe : DbCommandInterceptor
    {
        private int _writes;
        private volatile bool _enabled;

        public int Writes => _writes;

        public void Start()
        {
            _writes = 0;
            _enabled = true;
        }

        public void Stop() => _enabled = false;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                _enabled
                && command.CommandText.StartsWith("UPDATE ", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("pairings", StringComparison.OrdinalIgnoreCase)
            )
            {
                Interlocked.Increment(ref _writes);
            }
            return ValueTask.FromResult(result);
        }
    }
}
