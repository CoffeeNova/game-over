using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;
using Mediator;

namespace GameOver.Devices.Application.Accounts.GetDeviceAccounts;

public sealed class GetDeviceAccountsHandler : IQueryHandler<GetDeviceAccountsQuery, GetDeviceAccountsResult>
{
    private readonly IReadRepository<Device> _devices;
    private readonly IReadRepository<DeviceAccount> _accounts;

    public GetDeviceAccountsHandler(IReadRepository<Device> devices, IReadRepository<DeviceAccount> accounts)
    {
        _devices = devices;
        _accounts = accounts;
    }

    public async ValueTask<GetDeviceAccountsResult> Handle(
        GetDeviceAccountsQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);
        var device = await _devices.GetById(query.DeviceId, cancellationToken);
        if (device is null)
            return new NotFoundError();

        var accounts = await _accounts.List(new PresentAccountsOfDevice(device.Id), cancellationToken);
        return new DeviceAccountsModel([.. accounts.Select(DeviceAccountMapper.ToModel)]);
    }
}
