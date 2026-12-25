using Ardalis.Specification;
using GameOver.Policies.Domain.Limits;

namespace GameOver.Policies.Application.Limits;

internal sealed class PolicyOfChild : Specification<ChildPolicy>
{
    public PolicyOfChild(Guid familyId, Guid childId)
    {
        Query.Where(policy => policy.FamilyId == familyId && policy.ChildId == childId);
    }
}
