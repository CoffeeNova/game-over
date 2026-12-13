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

        public string? GivenName => ParentClaim(principal, ParentClaims.GivenName);
    }

    private static string? ParentClaim(ClaimsPrincipal principal, string type) =>
        principal.CallerIdentity(ParentClaims.IdentityType)?.FindFirst(type)?.Value;
}
