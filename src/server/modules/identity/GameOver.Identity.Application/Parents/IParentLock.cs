namespace GameOver.Identity.Application.Parents;

public interface IParentLock
{
    Task Acquire(ProviderAccount account, CancellationToken cancellationToken);
}
