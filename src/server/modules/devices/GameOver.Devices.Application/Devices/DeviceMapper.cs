using GameOver.Devices.Application.Devices.Models;
using GameOver.Devices.Domain.Devices;
using Riok.Mapperly.Abstractions;

namespace GameOver.Devices.Application.Devices;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class DeviceMapper
{
    public static partial DeviceModel ToModel(Device device);
}
