using Ardalis.Specification;
using GameOver.Devices.Domain.Accounts;

namespace GameOver.Devices.Application.Accounts.GetDeviceAccounts;

// Without the removed ones, by name (accounts without a name last).
internal sealed class PresentAccountsOfDevice : Specification<DeviceAccount>
{
    public PresentAccountsOfDevice(Guid deviceId)
    {
        Query
            .Where(account => account.DeviceId == deviceId && account.RemovedAt == null)
            .OrderBy(account => account.DisplayName)
            .ThenBy(account => account.Id);
    }
}
