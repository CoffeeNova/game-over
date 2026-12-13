using System.Security.Claims;

namespace GameOver.Identity.Contracts;

public static class CallerIdentityExtensions
{
    extension(ClaimsPrincipal principal)
    {
        // Ordinal on purpose: this match decides whether the caller is a parent or a device. Only the identity our
        // events classes add is trusted, so a claim of the same name in the token identity is ignored.
        public ClaimsIdentity? CallerIdentity(string identityType) =>
            principal.Identities.FirstOrDefault(identity =>
                string.Equals(identity.AuthenticationType, identityType, StringComparison.Ordinal)
            );
    }
}
