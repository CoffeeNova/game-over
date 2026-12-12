using Microsoft.EntityFrameworkCore;

namespace GameOver.Identity.Infrastructure.Persistence;

internal static class TransactionLockExtensions
{
    extension(IdentityDbContext context)
    {
        // A transaction-level advisory lock works before the row exists, where a row lock cannot. The module's unit of
        // work commits the transaction opened here, which releases the lock after all writes; a request that ends
        // without committing is rolled back when the context is disposed.
        public async Task AcquireTransactionLock(string key, CancellationToken cancellationToken)
        {
            if (context.Database.CurrentTransaction is null)
                await context.Database.BeginTransactionAsync(cancellationToken);

            await context.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))",
                cancellationToken
            );
        }
    }
}
