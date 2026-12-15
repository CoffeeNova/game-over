using Ardalis.Specification;
using GameOver.Families.Application.Children.Models;
using GameOver.Families.Domain.Children;

namespace GameOver.Families.Application.Children;

internal sealed class ChildProfilesOfFamily : Specification<ChildProfile, ChildProfileModel>
{
    public ChildProfilesOfFamily(Guid familyId)
    {
        Query.Where(child => child.FamilyId == familyId);
        Query.OrderBy(child => child.CreatedAt).ThenBy(child => child.Id);
        Query.Select(child => new ChildProfileModel(child.Id, child.DisplayName, child.Avatar));
    }
}
