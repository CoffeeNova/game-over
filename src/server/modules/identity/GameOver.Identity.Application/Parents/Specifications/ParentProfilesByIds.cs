using Ardalis.Specification;
using GameOver.Identity.Contracts.Parents;
using GameOver.Identity.Domain.Parents;

namespace GameOver.Identity.Application.Parents.Specifications;

public sealed class ParentProfilesByIds : Specification<Parent, ParentProfileModel>
{
    public ParentProfilesByIds(IReadOnlyCollection<Guid> parentIds)
    {
        ArgumentNullException.ThrowIfNull(parentIds);
        Query.Where(parent => parentIds.Contains(parent.Id));
        Query.Select(parent => new ParentProfileModel(parent.Id, parent.Login, parent.Email));
    }
}
