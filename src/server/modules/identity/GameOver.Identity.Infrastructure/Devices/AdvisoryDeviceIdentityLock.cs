using GameOver.Identity.Application.Devices;
using GameOver.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Identity.Infrastructure.Devices;

// A transaction-level advisory lock works before the row exists. The module's unit of work commits the transaction
// opened here, which releases the lock after all writes; an uncommitted one is rolled back when the context is disposed.
internal sealed class AdvisoryDeviceIdentityLock : IDeviceIdentityLock
{
    private readonly IdentityDbContext _context;

    public AdvisoryDeviceIdentityLock(IdentityDbContext context)
    {
        _context = context;
    }

    public async Task Acquire(Guid deviceId, CancellationToken cancellationToken)
    {
        if (_context.Database.CurrentTransaction is null)
            await _context.Database.BeginTransactionAsync(cancellationToken);

        var key = $"device-identity:{deviceId:D}";
        await _context.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))",
            cancellationToken
        );
    }
}
