using System.Security.Cryptography;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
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
    private string? _publicKey;

    private GameOverFactory? Factory { get; set; }

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var database = await MigratedDatabase.Create();
        Factory = new GameOverFactory(database.ConnectionString);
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

    private Pairing Create(string code) =>
        Pairing
            .Start(UserCode.From(code), _publicKey.ShouldNotBeNull(), "Windows 11", "1.2.3", _startedAt)
            .Value.ShouldBeOfType<Pairing>();

    private static void Confirm(Pairing pairing, Guid deviceId) =>
        pairing.Confirm(deviceId, _confirmedAt).Value.ShouldBeOfType<Pairing>();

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

    private async Task AssertStoredConfirmation(Guid pairingId, Guid deviceId)
    {
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<Pairing>>();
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
