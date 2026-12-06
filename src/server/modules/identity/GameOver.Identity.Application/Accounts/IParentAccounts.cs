namespace GameOver.Identity.Application.Accounts;

public interface IParentAccounts
{
    Task<bool> Exists(string normalizedEmail, CancellationToken cancellationToken);

    Task Create(string normalizedEmail, string password, CancellationToken cancellationToken);

    // Costs as much as the hashing in Create, so response time does not reveal that an account exists.
    void HashAndDiscard(string password);
}
