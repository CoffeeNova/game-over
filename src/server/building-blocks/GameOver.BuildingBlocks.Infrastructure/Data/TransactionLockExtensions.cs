using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

public static class TransactionLockExtensions
{
    // Both locks must hash a key the same way, or they do not exclude each other.
    private const string KeyHash = "hashtextextended({0}, 0)";
    private const string Lock = $"SELECT pg_advisory_xact_lock({KeyHash})";
    private const string TryLock = $"SELECT pg_try_advisory_xact_lock({KeyHash}) AS \"Value\"";

    extension(ModuleDbContext context)
    {
        // A transaction-level advisory lock works before the row exists, where a row lock cannot. The module's unit of
        // work commits the transaction opened here, which releases the lock after all writes; a request that ends
        // without committing is rolled back when the context is disposed.
        public async Task AcquireTransactionLock(string key, CancellationToken cancellationToken)
        {
            await context.BeginTransactionIfNone(cancellationToken);
            await context.Database.ExecuteSqlRawAsync(Lock, [key], cancellationToken);
        }

        // Takes the same lock without waiting. False when another transaction holds it.
        public async Task<bool> TryAcquireTransactionLock(string key, CancellationToken cancellationToken)
        {
            await context.BeginTransactionIfNone(cancellationToken);
            return await context.Database.SqlQueryRaw<bool>(TryLock, key).SingleAsync(cancellationToken);
        }

        private async Task BeginTransactionIfNone(CancellationToken cancellationToken)
        {
            if (context.Database.CurrentTransaction is null)
                await context.Database.BeginTransactionAsync(cancellationToken);
        }
    }
}
