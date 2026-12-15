using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Children;
using GameOver.Families.Domain.Children;
using GameOver.Families.Domain.Families;
using GameOver.Identity.Contracts.Parents;
using Mediator;

namespace GameOver.Families.Application.Families.GetFamily;

public sealed class GetFamilyHandler : IQueryHandler<GetFamilyQuery, GetFamilyResult>
{
    private readonly IReadRepository<Family> _families;
    private readonly IParentProfiles _profiles;
    private readonly IReadRepository<ChildProfile> _children;

    public GetFamilyHandler(
        IReadRepository<Family> families,
        IParentProfiles profiles,
        IReadRepository<ChildProfile> children
    )
    {
        _families = families;
        _profiles = profiles;
        _children = children;
    }

    public async ValueTask<GetFamilyResult> Handle(GetFamilyQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var family = await _families.GetById(query.FamilyId, cancellationToken);
        if (family is null)
            return new NotFoundError();

        var memberIds = family.Members.Select(member => member.ParentId).ToList();
        var profiles = await _profiles.List(memberIds, cancellationToken);
        var children = await _children.List(new ChildProfilesOfFamily(family.Id), cancellationToken);
        return FamilyMapper.ToModel(family, profiles, children);
    }
}
