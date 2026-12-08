using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Identity.Infrastructure.Accounts;

// A PostgreSQL transaction-level advisory lock keyed by the email works before the account exists, where a row lock
// cannot. The module's unit of work commits the transaction opened here, which releases the lock after all writes; a
// request that ends without committing is rolled back when the context is disposed.
internal sealed class AdvisoryAccountLock : IAccountLock
{
    private readonly IdentityDbContext _context;

    public AdvisoryAccountLock(IdentityDbContext context)
    {
        _context = context;
    }

    public async Task Acquire(string normalizedEmail, CancellationToken cancellationToken)
    {
        if (_context.Database.CurrentTransaction is null)
            await _context.Database.BeginTransactionAsync(cancellationToken);

        await _context.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({normalizedEmail}, 0))",
            cancellationToken
        );
    }
}
