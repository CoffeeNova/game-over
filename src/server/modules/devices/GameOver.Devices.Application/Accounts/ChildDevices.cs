using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Contracts.Accounts;
using GameOver.Devices.Domain.Accounts;

namespace GameOver.Devices.Application.Accounts;

internal sealed class ChildDevices : IChildDevices
{
    private readonly IReadRepository<DeviceAccount> _accounts;

    public ChildDevices(IReadRepository<DeviceAccount> accounts)
    {
        _accounts = accounts;
    }

    public async Task<IReadOnlyList<Guid>> List(Guid familyId, Guid childId, CancellationToken cancellationToken)
    {
        var deviceIds = await _accounts.List(new DeviceIdsOfChildAccounts(familyId, childId), cancellationToken);
        return [.. deviceIds.Distinct().Order()];
    }
}
