using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.Families.Contracts.Children;
using GameOver.Policies.Domain.Limits;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.Policies.Application.Limits.RemovePolicy;

internal sealed class RemovePolicyHandler : IIntegrationEventHandler<ChildProfileRemoved>, IPolicyRemoval
{
    private readonly IRepository<ChildPolicy> _policies;
    private readonly IRepository<ChildPolicyVersion> _versions;
    private readonly IModuleCommits _commits;
    private readonly ILogger<RemovePolicyHandler> _logger;

    public RemovePolicyHandler(
        IRepository<ChildPolicy> policies,
        IRepository<ChildPolicyVersion> versions,
        [FromKeyedServices(PoliciesModule.Key)] IModuleCommits commits,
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
        return Remove(integrationEvent.FamilyId, integrationEvent.ChildId, cancellationToken);
    }

    public Task Remove(Guid familyId, Guid childId, CancellationToken cancellationToken) =>
        CommitAttempts.Run(token => TryRemove(familyId, childId, token), cancellationToken);

    private async Task<CommitResult> TryRemove(Guid familyId, Guid childId, CancellationToken cancellationToken)
    {
        var policy = await _policies.FirstOrDefault(new PolicyOfChild(familyId, childId), cancellationToken);
        var versions = await _versions.List(new VersionsOfChild(familyId, childId), cancellationToken);
        if (policy is null && versions.Count == 0)
            return new ChangesCommitted();

        Delete(policy, versions);
        var result = await _commits.Commit(cancellationToken);
        if (result.Value is ChangesCommitted)
            _logger.LogInformation("Removed the policy of removed child {ChildId}.", childId);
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
