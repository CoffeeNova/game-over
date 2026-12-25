using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

internal static class ConfirmedPairings
{
    // Claims, records an attempt, creates the provider identity, and completes the pairing: the state after a confirmation
    // without a device registry row.
    public static async Task<Guid> Confirm(PairingTestHost host, Guid pairingId)
    {
        var (deviceId, publicKey) = await Claim(host, pairingId);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var result = await identities.Create(
            new CreateDeviceIdentityRequest(deviceId, Guid.NewGuid(), publicKey, DateTimeOffset.MaxValue),
            Cancellation
        );
        result.Value.ShouldBeOfType<DeviceIdentityModel>();
        await Complete(host, pairingId);
        return deviceId;
    }

    public static async Task ConfirmWithoutIdentity(PairingTestHost host, Guid pairingId)
    {
        await Claim(host, pairingId);
        await Complete(host, pairingId);
    }

    public static async Task<DeviceIdentityModel> Find(PairingTestHost host, Guid deviceId)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var result = await identities.Find(deviceId, Cancellation);
        return result.Value.ShouldBeOfType<DeviceIdentityModel>();
    }

    // Leaves the pairing claimed (one attempt recorded) and returns the claimed device ID and the stored public key.
    public static async Task<(Guid DeviceId, string PublicKey)> Claim(PairingTestHost host, Guid pairingId)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var loaded = await Load(scope, pairingId);
        var deviceId = Guid.NewGuid();
        var now = host.Clock.GetUtcNow();
        loaded.Claim(deviceId, Guid.NewGuid(), "PC", Guid.NewGuid(), now).Value.ShouldBeOfType<PairingRequest>();
        loaded.RecordAttempt(now).Value.ShouldBeOfType<PairingRequest>();
        await StoredPairings.Commit(scope);
        return (deviceId, loaded.PublicKey);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private static async Task Complete(PairingTestHost host, Guid pairingId)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var loaded = await Load(scope, pairingId);
        loaded.Complete(host.Clock.GetUtcNow()).Value.ShouldBeOfType<PairingRequest>();
        await StoredPairings.Commit(scope);
    }

    private static async Task<PairingRequest> Load(AsyncServiceScope scope, Guid pairingId)
    {
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<PairingRequest>>();
        var pairing = await repository.GetById(pairingId, Cancellation);
        return pairing.ShouldNotBeNull();
    }
}
