using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Callers;
using GameOver.Devices.Domain.Devices;
using Mediator;

namespace GameOver.Devices.Application.Devices.GetCurrentDevice;

public sealed class GetCurrentDeviceHandler : IQueryHandler<GetCurrentDeviceQuery, GetCurrentDeviceResult>
{
    private readonly IReadRepository<Device> _devices;
    private readonly ICallerContext _caller;

    public GetCurrentDeviceHandler(IReadRepository<Device> devices, ICallerContext caller)
    {
        _devices = devices;
        _caller = caller;
    }

    public async ValueTask<GetCurrentDeviceResult> Handle(
        GetCurrentDeviceQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);
        var device = await _devices.FirstOrDefault(new DeviceById(_caller.RequiredDeviceId), cancellationToken);
        return device is null ? new NotFoundError() : DeviceMapper.ToModel(device);
    }
}
