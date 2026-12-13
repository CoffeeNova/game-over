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

    private static string? DeviceClaim(ClaimsPrincipal principal, string type) =>
        principal.CallerIdentity(DeviceClaims.IdentityType)?.FindFirst(type)?.Value;
}
