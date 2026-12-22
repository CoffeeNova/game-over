using Ardalis.Specification;
using GameOver.Devices.Domain.Accounts;

namespace GameOver.Devices.Application.Accounts;

// Removed accounts included.
internal sealed class AccountsOfDevice : Specification<DeviceAccount>
{
    public AccountsOfDevice(Guid deviceId)
    {
        Query.Where(account => account.DeviceId == deviceId);
    }
}
