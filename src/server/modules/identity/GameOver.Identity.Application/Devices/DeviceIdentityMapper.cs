using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Domain.Devices;
using Riok.Mapperly.Abstractions;

namespace GameOver.Identity.Application.Devices;

// Only the members of the model are read from the identity; the additional parameters are matched by name.
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class DeviceIdentityMapper
{
    [MapProperty(nameof(DeviceIdentity.Id), nameof(DeviceIdentityModel.DeviceId))]
    public static partial DeviceIdentityModel ToModel(
        DeviceIdentity identity,
        Uri tokenEndpoint,
        string assertionAudience,
        IReadOnlyList<string> scopes
    );
}
