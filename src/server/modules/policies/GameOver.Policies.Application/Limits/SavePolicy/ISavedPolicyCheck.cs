using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Policies.Domain.Limits;

namespace GameOver.Policies.Application.Limits.SavePolicy;

public interface ISavedPolicyCheck
{
    Task<SavedPolicyResult> Run(ChildPolicy policy, CancellationToken cancellationToken);
}

public sealed record SavedPolicyKept;

public union SavedPolicyResult(SavedPolicyKept, NotFoundError);
