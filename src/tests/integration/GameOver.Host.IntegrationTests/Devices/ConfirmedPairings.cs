using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

internal static class ConfirmedPairings
{
    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    public static async Task<Guid> Confirm(PairingTestHost host, Guid pairingId)
    {
        var (deviceId, publicKey) = await Claim(host, pairingId);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var result = await identities.Create(
            new CreateDeviceIdentityRequest(deviceId, Guid.NewGuid(), publicKey),
            Cancellation
        );
        result.Value.ShouldBeOfType<DeviceIdentityModel>();
        return deviceId;
    }

    public static async Task ConfirmWithoutIdentity(PairingTestHost host, Guid pairingId) =>
        await Claim(host, pairingId);

    public static async Task<DeviceIdentityModel> Find(PairingTestHost host, Guid deviceId)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var result = await identities.Find(deviceId, Cancellation);
        return result.Value.ShouldBeOfType<DeviceIdentityModel>();
    }

    private static async Task<(Guid DeviceId, string PublicKey)> Claim(PairingTestHost host, Guid pairingId)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<Pairing>>();
        var pairing = await repository.GetById(pairingId, Cancellation);
        var loaded = pairing.ShouldNotBeNull();
        var deviceId = Guid.NewGuid();
        loaded.Confirm(deviceId, host.Clock.GetUtcNow()).Value.ShouldBeOfType<Pairing>();
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key).SaveChanges(Cancellation);
        return (deviceId, loaded.PublicKey);
    }
}
