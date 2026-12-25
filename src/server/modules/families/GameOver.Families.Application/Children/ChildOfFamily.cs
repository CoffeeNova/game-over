using Ardalis.Specification;
using GameOver.Families.Domain.Children;

namespace GameOver.Families.Application.Children;

// The query filter admits every family of the caller, so the family is matched here too.
internal sealed class ChildOfFamily : Specification<ChildProfile>
{
    public ChildOfFamily(Guid familyId, Guid childId)
    {
        Query.Where(child => child.Id == childId && child.FamilyId == familyId);
    }
}
