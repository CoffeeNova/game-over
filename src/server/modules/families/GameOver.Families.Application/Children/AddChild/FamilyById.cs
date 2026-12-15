using Ardalis.Specification;
using GameOver.Families.Domain.Families;

namespace GameOver.Families.Application.Children.AddChild;

internal sealed class FamilyById : Specification<Family>
{
    public FamilyById(Guid familyId)
    {
        Query.Where(family => family.Id == familyId);
    }
}
