using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Domain.Devices;
using Mediator;

namespace GameOver.Devices.Application.Devices.ListFamilyDevices;

public sealed class ListFamilyDevicesHandler : IQueryHandler<ListFamilyDevicesQuery, ListFamilyDevicesResult>
{
    private readonly IReadRepository<Device> _devices;
    private readonly ICallerContext _caller;

    public ListFamilyDevicesHandler(IReadRepository<Device> devices, ICallerContext caller)
    {
        _devices = devices;
        _caller = caller;
    }

    public async ValueTask<ListFamilyDevicesResult> Handle(
        ListFamilyDevicesQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!_caller.IsMemberOf(query.FamilyId))
            return new NotFoundError();

        var devices = await _devices.List(new DevicesOfFamily(query.FamilyId), cancellationToken);
        return new FamilyDevicesModel([.. devices.Select(DeviceMapper.ToModel)]);
    }
}
