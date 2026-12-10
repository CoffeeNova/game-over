namespace GameOver.Identity.Application.Parents.Provider;

public interface IIdentityProviderAccounts
{
    Task DeleteAccount(ProviderAccount account, CancellationToken cancellationToken);

    Task EndSessions(ProviderAccount account, CancellationToken cancellationToken);
}
