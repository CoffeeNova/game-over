using Ardalis.Specification;
using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.Application.Devices;

internal sealed class DeviceById : Specification<Device>
{
    public DeviceById(Guid deviceId)
    {
        Query.Where(device => device.Id == deviceId);
    }
}
