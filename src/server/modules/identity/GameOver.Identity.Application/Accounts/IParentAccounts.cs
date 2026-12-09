namespace GameOver.Identity.Application.Accounts;

public interface IParentAccounts
{
    Task<ParentAccount?> Find(string normalizedEmail, CancellationToken cancellationToken);

    Task<ParentAccount?> FindById(Guid id, CancellationToken cancellationToken);

    Task<Guid> CreateUnverified(string normalizedEmail, DateTimeOffset createdAt, CancellationToken cancellationToken);

    string HashPassword(string password);

    Task Activate(Guid userId, string passwordHash, string locale, CancellationToken cancellationToken);
}
