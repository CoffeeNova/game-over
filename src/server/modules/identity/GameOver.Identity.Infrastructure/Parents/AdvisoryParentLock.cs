using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Infrastructure.Data;

namespace GameOver.Identity.Infrastructure.Parents;

// Keyed by the provider account, so it works before the parent row exists.
internal sealed class AdvisoryParentLock : IParentLock
{
    private readonly IdentityDbContext _context;

    public AdvisoryParentLock(IdentityDbContext context)
    {
        _context = context;
    }

    public Task Acquire(ProviderAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        return _context.AcquireTransactionLock($"external-login:{account.Issuer}|{account.Subject}", cancellationToken);
    }
}
