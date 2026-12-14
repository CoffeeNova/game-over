using Ardalis.Specification;
using GameOver.Families.Domain.Families;

namespace GameOver.Families.Application.Families.GetFamily;

// GetById would skip the family query filter, so a lookup always goes through a specification.
public sealed class FamilyById : Specification<Family>
{
    public FamilyById(Guid familyId)
    {
        Query.Where(family => family.Id == familyId);
    }
}
