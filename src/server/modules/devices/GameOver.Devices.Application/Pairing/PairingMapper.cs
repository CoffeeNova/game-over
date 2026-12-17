using GameOver.Devices.Application.Pairing.Models;
using GameOver.Identity.Contracts.Devices;
using Riok.Mapperly.Abstractions;

namespace GameOver.Devices.Application.Pairing;

[Mapper]
internal static partial class PairingMapper
{
    public static partial PairingIdentityModel ToModel(DeviceIdentityModel identity);
}
