using GameOver.Devices.Application.Devices.Models;
using GameOver.Shared.Contracts.Devices;
using Riok.Mapperly.Abstractions;

namespace GameOver.Devices.Api.Devices;

[Mapper]
internal static partial class DeviceResponseMapper
{
    public static partial DeviceResponse ToResponse(DeviceModel model);
}
