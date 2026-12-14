using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Domain.Families;
using GameOver.Identity.Contracts.Parents;
using Mediator;

namespace GameOver.Families.Application.Families.GetFamily;

public sealed class GetFamilyHandler : IQueryHandler<GetFamilyQuery, GetFamilyResult>
{
    private readonly IReadRepository<Family> _families;
    private readonly IParentProfiles _profiles;

    public GetFamilyHandler(IReadRepository<Family> families, IParentProfiles profiles)
    {
        _families = families;
        _profiles = profiles;
    }

    public async ValueTask<GetFamilyResult> Handle(GetFamilyQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var family = await _families.FirstOrDefault(new FamilyById(query.FamilyId), cancellationToken);
        if (family is null)
            return new NotFoundError();

        var memberIds = family.Members.Select(member => member.ParentId).ToList();
        var profiles = await _profiles.List(memberIds, cancellationToken);
        return FamilyMapper.ToModel(family, profiles);
    }
}
