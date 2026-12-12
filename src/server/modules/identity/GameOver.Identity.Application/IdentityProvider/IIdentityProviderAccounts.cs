namespace GameOver.Identity.Application.IdentityProvider;

public interface IIdentityProviderAccounts
{
    Task DeleteAccount(ProviderAccount account, CancellationToken cancellationToken);

    Task EndSessions(ProviderAccount account, CancellationToken cancellationToken);
}
