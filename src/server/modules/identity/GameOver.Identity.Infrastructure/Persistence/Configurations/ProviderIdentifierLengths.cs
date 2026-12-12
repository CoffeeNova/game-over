namespace GameOver.Identity.Infrastructure.Persistence.Configurations;

// OIDC sets no limit on issuer and subject (Zitadel: digits); a key ID is a provider identifier like a subject.
internal static class ProviderIdentifierLengths
{
    public const int IssuerLength = 512;
    public const int SubjectLength = 255;
    public const int KeyIdLength = 255;
}
