namespace GameOver.Identity.Application.Accounts;

// Serializes work on one email address until the unit of work commits or the request ends.
public interface IAccountLock
{
    Task Acquire(string normalizedEmail, CancellationToken cancellationToken);
}
