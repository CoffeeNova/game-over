using GameOver.BuildingBlocks.Application.Data;
using GameOver.Identity.Application.Parents.Specifications;
using GameOver.Identity.Contracts.Parents;
using GameOver.Identity.Domain.Parents;
using Mediator;

namespace GameOver.Identity.Application.Parents.ListParentProfiles;

public sealed class ListParentProfilesHandler
    : IQueryHandler<ListParentProfilesQuery, IReadOnlyList<ParentProfileModel>>
{
    private readonly IReadRepository<Parent> _parents;

    public ListParentProfilesHandler(IReadRepository<Parent> parents)
    {
        _parents = parents;
    }

    public async ValueTask<IReadOnlyList<ParentProfileModel>> Handle(
        ListParentProfilesQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ParentIds.Count == 0)
            return [];

        return await _parents.List(new ParentProfilesByIds(query.ParentIds), cancellationToken);
    }
}
