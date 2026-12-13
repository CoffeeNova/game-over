using GameOver.BuildingBlocks.Infrastructure.Persistence;
using GameOver.Families.Application.Callers;
using GameOver.Families.Domain.Members;
using GameOver.Families.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Families.Infrastructure.Members;

internal sealed class FamilyMemberships : IFamilyMemberships
{
    private readonly FamiliesDbContext _context;

    public FamilyMemberships(FamiliesDbContext context) => _context = context;

    // The caller is not resolved yet when this runs, so it must see memberships across all families.
    public async Task<IReadOnlyList<Guid>> ListFamilyIdsOfParent(Guid parentId, CancellationToken cancellationToken) =>
        await _context
            .Set<FamilyMember>()
            .AcrossFamilies()
            .AsNoTracking()
            .Where(member => member.ParentId == parentId)
            .Select(member => member.FamilyId)
            .ToListAsync(cancellationToken);
}
