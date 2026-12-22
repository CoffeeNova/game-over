using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Devices.Application.Accounts;
using GameOver.Devices.Infrastructure.Data;

namespace GameOver.Devices.Infrastructure.Accounts;

internal sealed class AdvisoryDeviceAccountsLock : IDeviceAccountsLock
{
    private readonly DevicesDbContext _database;

    public AdvisoryDeviceAccountsLock(DevicesDbContext database)
    {
        _database = database;
    }

    public Task Acquire(Guid deviceId, CancellationToken cancellationToken) =>
        _database.AcquireTransactionLock(DeviceAccountsLockKey.For(deviceId), cancellationToken);
}
