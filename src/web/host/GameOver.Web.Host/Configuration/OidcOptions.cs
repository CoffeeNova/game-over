namespace GameOver.Web.Host.Configuration;

internal sealed class OidcOptions
{
    public const string SectionName = "Oidc";

    public required string Authority { get; init; }

    public required string ClientId { get; init; }

    public required string ClientSecret { get; init; }

    // The scope that makes the provider put the API audience into the access token. Its form depends on the provider.
    public required string AudienceScope { get; init; }

    // Plain http to the provider is a local convenience only. Off by default; set it only for local runs.
    public bool AllowInsecureHttp { get; init; }
}
