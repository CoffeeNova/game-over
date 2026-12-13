using System.Security.Claims;

namespace GameOver.Identity.Contracts.Devices;

public static class DevicePrincipalExtensions
{
    extension(ClaimsPrincipal principal)
    {
        public Guid? DeviceId => Guid.TryParse(DeviceClaim(principal, DeviceClaims.DeviceId), out var id) ? id : null;

        public Guid? DeviceFamilyId =>
            Guid.TryParse(DeviceClaim(principal, DeviceClaims.FamilyId), out var id) ? id : null;
    }

    // Only the identity our events class adds is trusted: a claim of the same name in the token identity is ignored.
    private static string? DeviceClaim(ClaimsPrincipal principal, string type) =>
        principal
            .Identities.FirstOrDefault(identity =>
                string.Equals(identity.AuthenticationType, DeviceClaims.IdentityType, StringComparison.Ordinal)
            )
            ?.FindFirst(type)
            ?.Value;
}
