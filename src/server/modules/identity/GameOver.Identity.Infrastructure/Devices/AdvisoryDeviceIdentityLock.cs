using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Identity.Application.Devices;
using GameOver.Identity.Infrastructure.Data;

namespace GameOver.Identity.Infrastructure.Devices;

internal sealed class AdvisoryDeviceIdentityLock : IDeviceIdentityLock
{
    private readonly IdentityDbContext _context;

    public AdvisoryDeviceIdentityLock(IdentityDbContext context)
    {
        _context = context;
    }

    public Task Acquire(Guid deviceId, CancellationToken cancellationToken) =>
        _context.AcquireTransactionLock($"device-identity:{deviceId:D}", cancellationToken);
}
