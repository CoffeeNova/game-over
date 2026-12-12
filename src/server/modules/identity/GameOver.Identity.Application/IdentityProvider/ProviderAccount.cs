namespace GameOver.Identity.Application.IdentityProvider;

public sealed record ProviderAccount(string Issuer, string Subject)
{
    public override string ToString() => nameof(ProviderAccount);
}
