namespace GameOver.Windows.Application.Data;

/// <summary>
/// Commits all changes of one operation (one service scope) together. Discard the scope when it fails.
/// </summary>
public interface IUnitOfWork
{
    Task SaveChanges(CancellationToken cancellationToken);
}
