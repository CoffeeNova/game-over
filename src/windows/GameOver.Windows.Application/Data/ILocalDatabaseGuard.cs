namespace GameOver.Windows.Application.Data;

public sealed record ChangesSaved(int Rows);

// Never carries the message of the failure: it can contain a SID.
public sealed record LocalDatabaseError(int? SqliteErrorCode);

public union LocalDatabaseResult(ChangesSaved, LocalDatabaseError);

public interface ILocalDatabaseGuard
{
    /// <summary>The operation returns the number of rows it wrote.</summary>
    Task<LocalDatabaseResult> Run(Func<CancellationToken, Task<int>> operation, CancellationToken cancellationToken);
}
