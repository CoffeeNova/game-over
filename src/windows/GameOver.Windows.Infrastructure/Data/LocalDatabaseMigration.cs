using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace GameOver.Windows.Infrastructure.Data;

// Runs as the first hosted service. A failed migration throws: the host does not start and the service manager
// restarts the service.
internal sealed class LocalDatabaseMigration : IHostedService
{
    private const string LockTable = "__EFMigrationsLock";
    private const string CountRows = $"SELECT COUNT(*) AS Value FROM \"{LockTable}\"";
    private const string DeleteRows = $"DELETE FROM \"{LockTable}\"";

    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(5);

    private readonly IDbContextFactory<LocalDbContext> _factory;

    public LocalDatabaseMigration(IDbContextFactory<LocalDbContext> factory) => _factory = factory;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_timeout);
        await using var context = await _factory.CreateDbContextAsync(limit.Token);
        await ClearStaleLock(context, limit.Token);
        var pending = await context.Database.GetPendingMigrationsAsync(limit.Token);
        if (pending.Any())
            await context.Database.MigrateAsync(limit.Token);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // EF Core inserts a row into the lock table on every migration and a power cut can leave it, after which every
    // start would wait for it forever. The single-instance lock of the service makes the delete safe.
    private static async Task ClearStaleLock(LocalDbContext context, CancellationToken cancellationToken)
    {
        var tables = await context
            .Database.SqlQuery<int>(
                $"SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = {LockTable}"
            )
            .SingleAsync(cancellationToken);
        if (tables == 0)
            return;

        var rows = await context.Database.SqlQueryRaw<int>(CountRows).SingleAsync(cancellationToken);
        if (rows > 0)
            await context.Database.ExecuteSqlRawAsync(DeleteRows, cancellationToken);
    }
}
