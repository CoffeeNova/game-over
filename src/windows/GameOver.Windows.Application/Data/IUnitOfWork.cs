namespace GameOver.Windows.Application.Data;

/// <summary>
/// Commits all changes of one operation (one service scope) together. Discard the scope when it fails.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>Returns the number of rows written.</summary>
    Task<int> SaveChanges(CancellationToken cancellationToken);
}
