using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Domain.Devices;
using GameOver.Host.IntegrationTests.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

internal static class RegisteredDevices
{
    public static async Task<(Guid DeviceId, Guid FamilyId, string Token)> Register(TokenTestHost host, Guid familyId)
    {
        var device = Device
            .Create(familyId, "Laptop", DevicePlatform.Windows, "Windows 11", "1.2.3", TimeProvider.System.GetUtcNow())
            .Value.ShouldBeOfType<Device>();
        await Save(host, device);
        var identity = await host.CreateDevice(familyId, device.Id);
        return (device.Id, familyId, identity.Token);
    }

    private static async Task Save(TokenTestHost host, Device device)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [device.FamilyId]);
        scope.ServiceProvider.GetRequiredService<IRepository<Device>>().Add(device);
        await scope
            .ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key)
            .SaveChanges(TestContext.CurrentContext.CancellationToken);
    }
}
