using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Policies.Application.Limits;

public interface IPolicyCommits
{
    Task<PolicyCommitResult> Commit(CancellationToken cancellationToken);
}

public sealed record PolicyCommitted;

public sealed record PolicyChangedError : IError;

public union PolicyCommitResult(PolicyCommitted, PolicyChangedError);
