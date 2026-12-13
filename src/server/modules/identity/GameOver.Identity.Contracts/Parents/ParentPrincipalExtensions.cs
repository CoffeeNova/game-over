using System.Security.Claims;

namespace GameOver.Identity.Contracts.Parents;

public static class ParentPrincipalExtensions
{
    extension(ClaimsPrincipal principal)
    {
        public Guid? ParentId => Guid.TryParse(ParentClaim(principal, ParentClaims.ParentId), out var id) ? id : null;

        public bool IsEmailVerified =>
            bool.TryParse(ParentClaim(principal, ParentClaims.EmailVerified), out var verified) && verified;

        public string? VerifiedEmail => ParentClaim(principal, ParentClaims.VerifiedEmail);
    }

    // Only the identity our events class adds is trusted: a claim of the same name in the token identity is ignored.
    private static string? ParentClaim(ClaimsPrincipal principal, string type) =>
        principal
            .Identities.FirstOrDefault(identity =>
                string.Equals(identity.AuthenticationType, ParentClaims.IdentityType, StringComparison.Ordinal)
            )
            ?.FindFirst(type)
            ?.Value;
}
