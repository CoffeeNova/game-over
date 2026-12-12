namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal static class ZitadelPaths
{
    public static string Segment(string identifier)
    {
        if (identifier is "." or "..")
            throw new ArgumentException("Identity provider identifier cannot be a dot segment.", nameof(identifier));
        return Uri.EscapeDataString(identifier);
    }
}
