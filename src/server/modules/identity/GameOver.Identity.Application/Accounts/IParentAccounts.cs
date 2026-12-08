namespace GameOver.Identity.Application.Accounts;

public interface IParentAccounts
{
    Task<ParentAccount?> Find(string normalizedEmail, CancellationToken cancellationToken);

    Task<ParentAccount?> FindById(Guid id, CancellationToken cancellationToken);

    // The account holds no password until its email is verified.
    Task<Guid> CreateUnverified(string normalizedEmail, DateTimeOffset createdAt, CancellationToken cancellationToken);

    // Costs the same on every registration path, so response time does not reveal whether an account exists.
    string HashPassword(string password);

    Task Activate(Guid userId, string passwordHash, string locale, CancellationToken cancellationToken);
}
