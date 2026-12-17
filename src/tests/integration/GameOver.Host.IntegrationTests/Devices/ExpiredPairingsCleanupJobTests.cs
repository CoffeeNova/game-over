using System.Security.Cryptography;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Application;
using GameOver.Devices.Domain.Pairing;
using GameOver.Devices.Infrastructure.Data;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class ExpiredPairingsCleanupJobTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
    private GameOverFactory? _factory;
    private PairingCleanupBatchProbe _batchProbe = null!;
    private string _publicKey = null!;
    private int _nextCode;

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var database = await MigratedDatabase.Create();
        _batchProbe = new PairingCleanupBatchProbe(database.ConnectionString);
        _factory = new GameOverFactory(database.ConnectionString, ConfigureServices);
        using var rsa = RSA.Create(2048);
        _publicKey = rsa.ExportSubjectPublicKeyInfoPem();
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
        (await Find(pairing.Id)).ShouldBeNull();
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
        (await Find(pairing.Id)).ShouldNotBeNull();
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
        (await Find(pairing.Id)).ShouldNotBeNull();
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
        (await Find(pairing.Id)).ShouldBeNull();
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
        (await Find(pairing.Id)).ShouldNotBeNull();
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
        (await Find(pairing.Id)).ShouldBeNull();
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
        (await Find(pairing.Id)).ShouldBeNull();
    }

    [Test]
    public async Task Run_CommitsBoundedBatches_WhenBothRetentionGroupsExceed500Rows()
    {
        // Arrange
        var pairings = CreateBatchData();
        await Insert(pairings);

        // Act
        await RunWithBatchProbe(pairings);

        // Assert
        _batchProbe.DeletedRows.Count.ShouldBeGreaterThanOrEqualTo(4);
        _batchProbe.DeletedRows.ShouldAllBe(count => count > 0 && count <= 500);
        _batchProbe.DeletedRows.Sum().ShouldBe(pairings.Length);
        (await _batchProbe.CountRemaining(CancellationToken)).ShouldBe(0);
    }

    private void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(_now));
        services.ConfigureDbContext<DevicesDbContext>(options => options.AddInterceptors(_batchProbe));
    }

    private Pairing[] CreateBatchData() =>
        [
            .. Enumerable.Range(0, 501).Select(_ => Unconfirmed(_now.AddHours(-2))),
            .. Enumerable.Range(0, 501).Select(_ => Confirmed(_now.AddHours(-25))),
        ];

    private async Task RunWithBatchProbe(Pairing[] pairings)
    {
        _batchProbe.Start([.. pairings.Select(pairing => pairing.Id)]);
        try
        {
            await RunCleanup();
        }
        finally
        {
            _batchProbe.Stop();
        }
    }

    private Pairing Unconfirmed(DateTimeOffset expiresAt) => Create(expiresAt - Pairing.Lifetime);

    private Pairing Confirmed(DateTimeOffset confirmedAt)
    {
        var pairing = Create(confirmedAt.AddMinutes(-1));
        return pairing.Confirm(Guid.NewGuid(), confirmedAt).Value.ShouldBeOfType<Pairing>();
    }

    private Pairing Create(DateTimeOffset startedAt)
    {
        var characters = string.Create(UserCode.Length, _nextCode++, WriteCode);
        return Pairing
            .Start(UserCode.From(characters), _publicKey, "Windows 11", "1.2.3", startedAt)
            .Value.ShouldBeOfType<Pairing>();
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

    private async Task Insert(Pairing[] pairings)
    {
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<Pairing>>();
        foreach (var pairing in pairings)
            repository.Add(pairing);
        await scope
            .ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key)
            .SaveChanges(CancellationToken);
    }

    private async Task RunCleanup()
    {
        await using var scope = CreateScope();
        var job = scope
            .ServiceProvider.GetServices<ICleanupJob>()
            .SingleOrDefault(job => job.Name == "devices-pairings");
        await job.ShouldNotBeNull("Devices must register the pairing cleanup job.").Run(CancellationToken);
    }

    private async Task<Pairing?> Find(Guid pairingId)
    {
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<Pairing>>();
        return await repository.GetById(pairingId, CancellationToken);
    }
}
