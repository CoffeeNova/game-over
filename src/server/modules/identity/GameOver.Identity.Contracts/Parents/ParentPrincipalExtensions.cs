using System.Security.Claims;

namespace GameOver.Identity.Contracts.Parents;

public static class ParentPrincipalExtensions
{
    extension(ClaimsPrincipal principal)
    {
        public Guid? ParentId =>
            Guid.TryParse(principal.FindFirst(ParentClaims.ParentId)?.Value, out var id) ? id : null;

        public bool IsEmailVerified =>
            bool.TryParse(principal.FindFirst(ParentClaims.EmailVerified)?.Value, out var verified) && verified;

        // The provider's email, set only when the provider marks it verified.
        public string? VerifiedEmail => principal.FindFirst(ParentClaims.VerifiedEmail)?.Value;
    }
}
