using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Domain.Devices;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

internal static class ConfirmedPairings
{
    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    public static async Task<Guid> Confirm(PairingTestHost host, Guid pairingId)
    {
        var device = RegisteredDevices.Create(Guid.NewGuid());
        var publicKey = await Claim(host, pairingId, device.Id);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var result = await identities.Create(
            new CreateDeviceIdentityRequest(device.Id, device.FamilyId, publicKey),
            Cancellation
        );
        result.Value.ShouldBeOfType<DeviceIdentityModel>();
        await Complete(host, pairingId, device);
        return device.Id;
    }

    public static async Task ConfirmWithoutIdentity(PairingTestHost host, Guid pairingId)
    {
        var device = RegisteredDevices.Create(Guid.NewGuid());
        await Claim(host, pairingId, device.Id);
        await Complete(host, pairingId, device);
    }

    public static async Task<DeviceIdentityModel> Find(PairingTestHost host, Guid deviceId)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var identities = scope.ServiceProvider.GetRequiredService<IDeviceIdentities>();
        var result = await identities.Find(deviceId, Cancellation);
        return result.Value.ShouldBeOfType<DeviceIdentityModel>();
    }

    public static async Task<string> Claim(PairingTestHost host, Guid pairingId, Guid deviceId)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<Pairing>>();
        var pairing = await repository.GetById(pairingId, Cancellation);
        var loaded = pairing.ShouldNotBeNull();
        loaded.Claim(deviceId, host.Clock.GetUtcNow()).Value.ShouldBeOfType<Pairing>();
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key).SaveChanges(Cancellation);
        return loaded.PublicKey;
    }

    private static async Task Complete(PairingTestHost host, Guid pairingId, Device device)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [device.FamilyId]);
        var pairings = scope.ServiceProvider.GetRequiredService<IRepository<Pairing>>();
        var pairing = await pairings.GetById(pairingId, Cancellation);
        pairing.ShouldNotBeNull().Complete(host.Clock.GetUtcNow()).Value.ShouldBeOfType<Pairing>();
        scope.ServiceProvider.GetRequiredService<IRepository<Device>>().Add(device);
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key).SaveChanges(Cancellation);
    }
}
