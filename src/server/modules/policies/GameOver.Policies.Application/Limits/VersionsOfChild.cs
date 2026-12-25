using Ardalis.Specification;
using GameOver.Policies.Domain.Limits;

namespace GameOver.Policies.Application.Limits;

internal sealed class VersionsOfChild : Specification<ChildPolicyVersion>
{
    public VersionsOfChild(Guid familyId, Guid childId)
    {
        Query.Where(version => version.FamilyId == familyId && version.ChildId == childId);
    }
}
