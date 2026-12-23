using GameOver.Windows.Application.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Windows.Infrastructure.Data;

internal sealed class LocalDatabaseGuard : ILocalDatabaseGuard
{
    public async Task<LocalDatabaseResult> Run(
        Func<CancellationToken, Task<int>> operation,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var rows = await operation(cancellationToken);
            return new ChangesSaved(rows);
        }
        catch (SqliteException exception)
        {
            return new LocalDatabaseError(exception.SqliteErrorCode);
        }
        catch (DbUpdateException exception)
        {
            return new LocalDatabaseError((exception.InnerException as SqliteException)?.SqliteErrorCode);
        }
    }
}
