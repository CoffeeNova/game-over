using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Identity.Infrastructure.Parents;

// A PostgreSQL transaction-level advisory lock keyed by the provider account works before the parent row exists,
// where a row lock cannot. The module's unit of work commits the transaction opened here, which releases the lock
// after all writes; a request that ends without committing is rolled back when the context is disposed.
internal sealed class AdvisoryParentLock : IParentLock
{
    private readonly IdentityDbContext _context;

    public AdvisoryParentLock(IdentityDbContext context)
    {
        _context = context;
    }

    public async Task Acquire(ProviderAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (_context.Database.CurrentTransaction is null)
            await _context.Database.BeginTransactionAsync(cancellationToken);

        var key = $"external-login:{account.Issuer}|{account.Subject}";
        await _context.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))",
            cancellationToken
        );
    }
}
