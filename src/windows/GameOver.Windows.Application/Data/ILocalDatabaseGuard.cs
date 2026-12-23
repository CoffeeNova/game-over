namespace GameOver.Windows.Application.Data;

public sealed record ChangesSaved(int Rows);

// Never carries the message of the failure: it can contain a SID.
public sealed record LocalDatabaseError(int? SqliteErrorCode);

public union LocalDatabaseResult(ChangesSaved, LocalDatabaseError);

public interface ILocalDatabaseGuard
{
    /// <summary>Runs an operation that returns the number of rows it wrote. Other failures are thrown.</summary>
    Task<LocalDatabaseResult> Run(Func<CancellationToken, Task<int>> operation, CancellationToken cancellationToken);
}
