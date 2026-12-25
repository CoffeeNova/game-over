using Ardalis.Specification;
using GameOver.Devices.Domain.Accounts;

namespace GameOver.Devices.Application.Accounts;

internal sealed class DeviceIdsOfChildAccounts : Specification<DeviceAccount, Guid>
{
    public DeviceIdsOfChildAccounts(Guid familyId, Guid childId)
    {
        Query
            .Where(account => account.FamilyId == familyId && account.ChildId == childId)
            .Select(account => account.DeviceId);
    }
}
