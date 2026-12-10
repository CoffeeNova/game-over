namespace GameOver.Identity.Application.Parents;

public sealed class IdentityProviderOptions
{
    public const string SectionName = "IdentityProvider";

    public required Uri Authority { get; set; }

    public required string Audience { get; set; }

    public required string ParentClientId { get; set; }

    public IdentityProviderManagementOptions Management { get; set; } = new();
}

public sealed class IdentityProviderManagementOptions
{
    public string? ServiceAccountKey { get; set; }
}
