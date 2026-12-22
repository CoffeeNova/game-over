using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Accounts;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Devices;

internal static class StoredAccounts
{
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

    public static async Task<IReadOnlyList<DeviceAccount>> List(IServiceProvider services, Guid familyId, Guid deviceId)
    {
        await using var scope = CreateScope(services, familyId);
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<DeviceAccount>>();
        return await repository.List(new EveryAccountOfDevice(deviceId), Cancellation);
    }

    // The returned scope holds the lock of the device's accounts until it is disposed, as a running report does.
    public static async Task<AsyncServiceScope> Lock(IServiceProvider services, Guid deviceId)
    {
        var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IDeviceAccountsLock>().Acquire(deviceId, Cancellation);
        return scope;
    }

    // Deletes in the scope that holds the lock and commits, which releases it.
    public static async Task Delete(AsyncServiceScope locked, DeviceAccount account)
    {
        locked
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [account.FamilyId]);
        var repository = locked.ServiceProvider.GetRequiredService<IRepository<DeviceAccount>>();
        repository.Remove(account);
        await locked.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(DevicesModule.Key).SaveChanges(Cancellation);
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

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
