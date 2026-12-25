namespace GameOver.Web.Host.Configuration;

internal sealed class OidcOptions
{
    public const string SectionName = "Oidc";

    public required string Authority { get; init; }

    public required string ClientId { get; init; }

    public required string ClientSecret { get; init; }

    public required string AudienceScope { get; init; }

    public bool AllowInsecureHttp { get; init; }
}
