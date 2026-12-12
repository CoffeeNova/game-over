namespace GameOver.Identity.Application.IdentityProvider;

public sealed class IdentityProviderOptions
{
    public const string SectionName = "IdentityProvider";

    public required Uri Authority { get; set; }

    // Compared with the token issuer and the issuer of stored accounts, so every reader must build it the same way.
    public string Issuer => Authority.AbsoluteUri.TrimEnd('/');

    public required string Audience { get; set; }

    public required string ParentClientId { get; set; }

    // Plain http to the provider is a local convenience only. Off by default; set it only for local runs.
    public bool AllowInsecureHttp { get; set; }

    // Where the API reaches the provider when its public address (the token issuer) does not resolve to it from
    // here, for example inside the dev compose network. Null: the API calls the provider at Authority.
    public Uri? BackchannelAddress { get; set; }

    public IdentityProviderManagementOptions Management { get; set; } = new();
}

public sealed class IdentityProviderManagementOptions
{
    public string? ServiceAccountKey { get; set; }
}
