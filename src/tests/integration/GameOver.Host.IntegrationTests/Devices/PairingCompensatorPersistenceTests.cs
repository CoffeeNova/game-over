using System.Data.Common;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Pairing.Compensation;
using GameOver.Devices.Domain.Devices;
using GameOver.Devices.Domain.Pairing;
using GameOver.Devices.Infrastructure.Data;
using GameOver.Host.IntegrationTests.Migrations;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class PairingCompensatorPersistenceTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
    private readonly CommitProbe _probe = new();
    private GameOverFactory _factory = null!;

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var database = await MigratedDatabase.Create();
        _factory = new GameOverFactory(database.ConnectionString, ConfigureServices);
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _factory.DisposeAsync();

    [Test]
    public async Task ForRequest_DoesNotRevoke_WhenCompleteCommittedBeforeResponseWasLost()
    {
        // Arrange
        var device = RegisteredDevices.Create(Guid.NewGuid());
        var pairing = await CreateClaimed("BCDFGHJK", device.Id);
        await CompleteWithLostResponse(pairing.Id, device, CommitFailure.After);
        var revoker = new CommittedFailureRevoker(_factory.Services, pairing.Id);

        // Act
        var result = await Compensate(pairing.Id, revoker);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationFinished>();
        revoker.Calls.ShouldBe(0);
        var stored = await Read(pairing.Id);
        stored.CompletedAt.ShouldNotBeNull();
        stored.FailedAt.ShouldBeNull();
    }

    [Test]
    public async Task ForRequest_RevokesFailedPairing_WhenCompleteFailedBeforeCommit()
    {
        // Arrange
        var device = RegisteredDevices.Create(Guid.NewGuid());
        var pairing = await CreateClaimed("LMNPQRST", device.Id);
        await CompleteWithLostResponse(pairing.Id, device, CommitFailure.Before);
        var revoker = new CommittedFailureRevoker(_factory.Services, pairing.Id);

        // Act
        var result = await Compensate(pairing.Id, revoker);

        // Assert
        result.Value.ShouldBeOfType<PairingCompensationFinished>();
        revoker.Calls.ShouldBe(1);
        var stored = await Read(pairing.Id);
        stored.CompletedAt.ShouldBeNull();
        stored.FailedAt.ShouldNotBeNull();
        stored.RevokedAt.ShouldNotBeNull();
    }

    [Test]
    public async Task ForRequest_DoesNotRevoke_WhenCompleteHoldsRowBeyondAbandonmentTimeout()
    {
        // Arrange
        var device = RegisteredDevices.Create(Guid.NewGuid());
        var pairing = await CreateClaimed("VWXZBCDF", device.Id);
        var revoker = new CommittedFailureRevoker(_factory.Services, pairing.Id);

        // Act / Assert
        await CompleteWithLostResponse(
            pairing.Id,
            device,
            CommitFailure.After,
            async () =>
            {
                var result = await Compensate(pairing.Id, revoker);
                result.Value.ShouldBeOfType<PairingCompensationUnavailable>();
                revoker.Calls.ShouldBe(0);
            }
        );
        var stored = await Read(pairing.Id);
        stored.CompletedAt.ShouldNotBeNull();
        stored.FailedAt.ShouldBeNull();
    }

    private void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(_now));
        services.ConfigureDbContext<DevicesDbContext>(options => options.AddInterceptors(_probe));
    }

    private async Task<Pairing> CreateClaimed(string code, Guid deviceId)
    {
        var pairing = Pairing.Start(UserCode.From(code), "normalized key", "Windows 11", "1.2.3", _now)
            .Value.ShouldBeOfType<Pairing>();
        pairing.Claim(deviceId, _now).Value.ShouldBeOfType<Pairing>();
        await using var scope = _factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IRepository<Pairing>>().Add(pairing);
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key).SaveChanges(Cancellation);
        return pairing;
    }

    private async Task CompleteWithLostResponse(
        Guid pairingId,
        Device device,
        CommitFailure failure,
        Func<Task>? whilePaused = null
    )
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [device.FamilyId]);
        var database = scope.ServiceProvider.GetRequiredService<DevicesDbContext>();
        await database.Database.BeginTransactionAsync(Cancellation);
        var pairing = await scope.ServiceProvider.GetRequiredService<IRepository<Pairing>>().GetById(pairingId, Cancellation);
        pairing.ShouldNotBeNull().Complete(_now).Value.ShouldBeOfType<Pairing>();
        scope.ServiceProvider.GetRequiredService<IRepository<Device>>().Add(device);
        _probe.Arm(failure);
        var save = scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key).SaveChanges(Cancellation);
        await _probe.Reached.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        try
        {
            if (whilePaused is not null)
                await whilePaused();
        }
        finally
        {
            _probe.Release();
        }
        var exception = await Should.ThrowAsync<InvalidOperationException>(() => save);
        exception.Message.ShouldBe(CommitProbe.FailureMessage);
    }

    private async Task<PairingCompensationResult> Compensate(Guid pairingId, IPairingIdentityRevoker revoker)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var attempts = scope.ServiceProvider.GetRequiredService<IPairingCompensationAttempts>();
        return await new PairingCompensator(attempts, revoker).ForRequest(pairingId, Cancellation);
    }

    private async Task<Pairing> Read(Guid pairingId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var pairing = await scope.ServiceProvider.GetRequiredService<IReadRepository<Pairing>>()
            .GetById(pairingId, Cancellation);
        return pairing.ShouldNotBeNull();
    }

    private enum CommitFailure
    {
        Before,
        After,
    }

    private sealed class CommitProbe : DbTransactionInterceptor
    {
        public const string FailureMessage = "Simulated lost commit response.";
        private TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private CommitFailure? _failure;

        public Task Reached => _reached.Task;

        public void Arm(CommitFailure failure)
        {
            _reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _failure = failure;
        }

        public void Release() => _release.TrySetResult();

        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            if (_failure is null)
                return result;
            _reached.TrySetResult();
            await _release.Task.WaitAsync(cancellationToken);
            if (_failure is CommitFailure.Before)
            {
                _failure = null;
                throw new InvalidOperationException(FailureMessage);
            }
            return result;
        }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default
        )
        {
            if (_failure is CommitFailure.After)
            {
                _failure = null;
                throw new InvalidOperationException(FailureMessage);
            }
            return Task.CompletedTask;
        }
    }

    private sealed class CommittedFailureRevoker : IPairingIdentityRevoker
    {
        private readonly IServiceProvider _services;
        private readonly Guid _pairingId;

        public CommittedFailureRevoker(IServiceProvider services, Guid pairingId)
        {
            _services = services;
            _pairingId = pairingId;
        }

        public int Calls { get; private set; }

        public async ValueTask<PairingIdentityRevocationResult> Revoke(Guid deviceId, CancellationToken cancellationToken)
        {
            await using var scope = _services.CreateAsyncScope();
            var pairing = await scope.ServiceProvider.GetRequiredService<IReadRepository<Pairing>>()
                .GetById(_pairingId, cancellationToken);
            var stored = pairing.ShouldNotBeNull();
            stored.DeviceId.ShouldBe(deviceId);
            stored.FailedAt.ShouldNotBeNull();
            stored.CompletedAt.ShouldBeNull();
            Calls++;
            return new PairingIdentityRevoked();
        }

        public ValueTask<PairingIdentityRevocationResult> TryRevoke(Guid deviceId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("This test exercises request compensation.");
    }
}
