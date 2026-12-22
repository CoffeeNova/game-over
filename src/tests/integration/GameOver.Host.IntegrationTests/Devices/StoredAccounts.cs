using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

// Device account rows written and read through the Devices data layer, without the API.
internal static class StoredAccounts
{
    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    public static DeviceAccount Create(Device device, string sid, string? name = "Masha", bool isAdmin = false) =>
        DeviceAccount.Create(device.FamilyId, device.Id, new AccountReport(sid, name, isAdmin));

    public static async Task Save(IServiceProvider services, params DeviceAccount[] accounts)
    {
        foreach (var family in accounts.GroupBy(account => account.FamilyId))
        {
            await using var scope = CreateScope(services, family.Key);
            var repository = scope.ServiceProvider.GetRequiredService<IRepository<DeviceAccount>>();
            foreach (var account in family)
                repository.Add(account);

            var unitOfWork = scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key);
            await unitOfWork.SaveChanges(Cancellation);
        }
    }

    // Every row of the device, removed ones too.
    public static async Task<IReadOnlyList<DeviceAccount>> List(IServiceProvider services, Guid familyId, Guid deviceId)
    {
        await using var scope = CreateScope(services, familyId);
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<DeviceAccount>>();
        return await repository.List(new EveryAccountOfDevice(deviceId), Cancellation);
    }

    private static AsyncServiceScope CreateScope(IServiceProvider services, Guid familyId)
    {
        var scope = services.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [familyId]);
        return scope;
    }

    private sealed class EveryAccountOfDevice : Specification<DeviceAccount>
    {
        public EveryAccountOfDevice(Guid deviceId)
        {
            Query.Where(account => account.DeviceId == deviceId);
        }
    }
}
