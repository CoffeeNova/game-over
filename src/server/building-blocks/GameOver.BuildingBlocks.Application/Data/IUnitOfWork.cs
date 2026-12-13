namespace GameOver.BuildingBlocks.Application.Data;

/// <summary>
/// Commits the changes of one module. Registered as a keyed service; the key is the module's Application assembly name.
/// </summary>
public interface IUnitOfWork
{
    Task SaveChanges(CancellationToken cancellationToken);
}
