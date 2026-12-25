using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.Families.Contracts.Children;
using GameOver.Policies.Domain.Limits;
using Microsoft.Extensions.Logging;

namespace GameOver.Policies.Application.Limits.RemovePolicy;

internal sealed class RemovePolicyHandler : IIntegrationEventHandler<ChildProfileRemoved>
{
    private readonly IRepository<ChildPolicy> _policies;
    private readonly IRepository<ChildPolicyVersion> _versions;
    private readonly IPolicyCommits _commits;
    private readonly ILogger<RemovePolicyHandler> _logger;

    public RemovePolicyHandler(
        IRepository<ChildPolicy> policies,
        IRepository<ChildPolicyVersion> versions,
        IPolicyCommits commits,
        ILogger<RemovePolicyHandler> logger
    )
    {
        _policies = policies;
        _versions = versions;
        _commits = commits;
        _logger = logger;
    }

    public Task Handle(ChildProfileRemoved integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return CommitAttempts.Run(token => Remove(integrationEvent, token), cancellationToken);
    }

    private async Task<PolicyCommitResult> Remove(ChildProfileRemoved removed, CancellationToken cancellationToken)
    {
        var policy = await _policies.FirstOrDefault(
            new PolicyOfChild(removed.FamilyId, removed.ChildId),
            cancellationToken
        );
        var versions = await _versions.List(
            new VersionsOfChild(removed.FamilyId, removed.ChildId),
            cancellationToken
        );
        if (policy is null && versions.Count == 0)
            return new PolicyCommitted();

        Delete(policy, versions);
        var result = await _commits.Commit(cancellationToken);
        if (result.Value is PolicyCommitted)
            _logger.LogInformation("Removed the policy of removed child {ChildId}.", removed.ChildId);
        return result;
    }

    private void Delete(ChildPolicy? policy, IReadOnlyList<ChildPolicyVersion> versions)
    {
        if (policy is not null)
            _policies.Remove(policy);
        foreach (var version in versions)
            _versions.Remove(version);
    }
}
