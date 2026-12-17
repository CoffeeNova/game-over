using System.Collections.Concurrent;
using GameOver.Devices.Application.Pairing.Compensation;
using GameOver.Devices.Domain.Pairing;
using GameOver.Devices.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Host.IntegrationTests.Devices;

internal enum FakeRevocationBehavior
{
    Busy,
    Fail,
}

internal sealed class FakePairingRevocationPlan
{
    private readonly ConcurrentDictionary<Guid, FakeRevocationBehavior> _behavior = new();

    public void Set(Guid deviceId, FakeRevocationBehavior behavior) => _behavior[deviceId] = behavior;

    public bool TryGet(Guid deviceId, out FakeRevocationBehavior behavior) => _behavior.TryGetValue(deviceId, out behavior);
}

internal sealed class FakePairingRevoker : IPairingIdentityRevoker
{
    private readonly DevicesDbContext _database;
    private readonly FakePairingRevocationPlan _plan;

    public FakePairingRevoker(DevicesDbContext database, FakePairingRevocationPlan plan)
    {
        _database = database;
        _plan = plan;
    }

    public async ValueTask<PairingIdentityRevocationResult> Revoke(Guid deviceId, CancellationToken cancellationToken)
    {
        var pairing = await _database.Set<Pairing>().AsNoTracking()
            .SingleAsync(entry => entry.DeviceId == deviceId, cancellationToken);
        pairing.FailedAt.ShouldNotBeNull();
        pairing.CompletedAt.ShouldBeNull();
        if (!_plan.TryGet(deviceId, out var behavior))
            return new PairingIdentityRevoked();
        if (behavior is FakeRevocationBehavior.Fail)
            throw new TimeoutException("Simulated identity failure.");
        return new PairingIdentityBusy();
    }

    public ValueTask<PairingIdentityRevocationResult> TryRevoke(Guid deviceId, CancellationToken cancellationToken) =>
        Revoke(deviceId, cancellationToken);
}
