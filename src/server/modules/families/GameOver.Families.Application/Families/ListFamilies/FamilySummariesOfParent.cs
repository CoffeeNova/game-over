using Ardalis.Specification;
using GameOver.Families.Application.Families.Models;
using GameOver.Families.Domain.Families;

namespace GameOver.Families.Application.Families.ListFamilies;

// The family query filter limits the rows to the caller's families; the parent ID selects the caller's own role. The
// Where guard drops a family whose membership for this parent was removed after the caller's scope was resolved, so
// that race no longer turns into a null role.
public sealed class FamilySummariesOfParent : Specification<Family, FamilySummaryModel>
{
    public FamilySummariesOfParent(Guid parentId)
    {
        Query.Where(family => family.Members.Any(member => member.ParentId == parentId));
        Query.OrderBy(family => family.Name);
        Query.Select(family => new FamilySummaryModel(
            family.Id,
            family.Name,
            family.Members.First(member => member.ParentId == parentId).Role
        ));
    }
}
