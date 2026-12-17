using System.Diagnostics;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Domain.Devices;

namespace GameOver.Identity.Application.Devices;

internal sealed class DevicePublicKeys : IDevicePublicKeys
{
    public DevicePublicKeyCheckResult Normalize(string publicKey) =>
        DevicePublicKey.Parse(publicKey) switch
        {
            DevicePublicKey key => new NormalizedDevicePublicKey(key.Pem),
            ValidationError invalid => invalid,
            null => throw new UnreachableException(),
        };
}
