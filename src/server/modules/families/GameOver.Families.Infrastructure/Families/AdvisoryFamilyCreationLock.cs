using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Families.Application.Families;
using GameOver.Families.Infrastructure.Data;

namespace GameOver.Families.Infrastructure.Families;

internal sealed class AdvisoryFamilyCreationLock : IFamilyCreationLock
{
    private readonly FamiliesDbContext _context;

    public AdvisoryFamilyCreationLock(FamiliesDbContext context)
    {
        _context = context;
    }

    public Task Acquire(Guid parentId, CancellationToken cancellationToken) =>
        _context.AcquireTransactionLock($"family-creation:{parentId:D}", cancellationToken);
}
