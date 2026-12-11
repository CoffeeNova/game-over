namespace GameOver.Identity.Application.Parents;

// Serializes work on one provider account until the unit of work commits or the request ends.
public interface IParentLock
{
    Task Acquire(ProviderAccount account, CancellationToken cancellationToken);
}
