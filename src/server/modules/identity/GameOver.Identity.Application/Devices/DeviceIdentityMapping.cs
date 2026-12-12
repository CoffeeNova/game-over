using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Domain.Devices;

namespace GameOver.Identity.Application.Devices;

internal static class DeviceIdentityMapping
{
    public static DeviceIdentityModel ToModel(DeviceIdentity identity, MachineSignIn signIn) =>
        new(
            identity.Id,
            identity.Subject,
            identity.KeyId,
            signIn.TokenEndpoint,
            signIn.AssertionAudience,
            signIn.Scopes
        );
}
