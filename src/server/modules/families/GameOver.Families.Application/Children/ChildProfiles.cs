using GameOver.BuildingBlocks.Application.Data;
using GameOver.Families.Contracts.Children;
using GameOver.Families.Domain.Children;

namespace GameOver.Families.Application.Children;

internal sealed class ChildProfiles : IChildProfiles
{
    private readonly IReadRepository<ChildProfile> _children;

    public ChildProfiles(IReadRepository<ChildProfile> children)
    {
        _children = children;
    }

    public async Task<bool> Exists(Guid familyId, Guid childId, CancellationToken cancellationToken)
    {
        var child = await _children.GetById(childId, cancellationToken);
        return child is not null && child.BelongsTo(familyId);
    }

    public async Task<Guid?> FindFamily(Guid childId, CancellationToken cancellationToken)
    {
        var child = await _children.GetById(childId, cancellationToken);
        return child?.FamilyId;
    }
}
