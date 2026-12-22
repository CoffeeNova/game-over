using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Domain.Devices;
using GameOver.Host.IntegrationTests.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

internal static class RegisteredDevices
{
    public const string Name = "Laptop";
    public const string OsVersion = "Windows 11";
    public const string ClientVersion = "1.2.3";

    public static async Task<(Guid DeviceId, Guid FamilyId, string Token)> Register(TokenTestHost host, Guid familyId)
    {
        var device = Create(familyId);
        await Save(host.Factory.Services, device);
        var identity = await host.CreateDevice(familyId, device.Id);
        return (device.Id, familyId, identity.Token);
    }

    public static Device Create(Guid familyId) =>
        Device
            .Create(Guid.CreateVersion7(), familyId, Name, DevicePlatform.Windows, OsVersion, ClientVersion)
            .Value.ShouldBeOfType<Device>();

    public static async Task Save(IServiceProvider services, Device device)
    {
        await using var scope = services.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [device.FamilyId]);
        scope.ServiceProvider.GetRequiredService<IRepository<Device>>().Add(device);
        await scope
            .ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key)
            .SaveChanges(TestContext.CurrentContext.CancellationToken);
    }
}
