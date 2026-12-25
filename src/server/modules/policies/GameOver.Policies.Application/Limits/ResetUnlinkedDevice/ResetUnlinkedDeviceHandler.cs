using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.Devices.Contracts.Accounts;
using GameOver.Policies.Domain.Limits;
using Microsoft.Extensions.Logging;

namespace GameOver.Policies.Application.Limits.ResetUnlinkedDevice;

internal sealed class ResetUnlinkedDeviceHandler : IIntegrationEventHandler<ChildAccountUnmapped>
{
    private readonly IRepository<ChildPolicy> _policies;
    private readonly IRepository<ChildPolicyVersion> _versions;
    private readonly IChildDevices _devices;
    private readonly IPolicyCommits _commits;
    private readonly TimeProvider _time;
    private readonly ILogger<ResetUnlinkedDeviceHandler> _logger;

    public ResetUnlinkedDeviceHandler(
        IRepository<ChildPolicy> policies,
        IRepository<ChildPolicyVersion> versions,
        IChildDevices devices,
        IPolicyCommits commits,
        TimeProvider time,
        ILogger<ResetUnlinkedDeviceHandler> logger
    )
    {
        _policies = policies;
        _versions = versions;
        _devices = devices;
        _commits = commits;
        _time = time;
        _logger = logger;
    }

    public Task Handle(ChildAccountUnmapped integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return CommitAttempts.Run(token => Reset(integrationEvent, token), cancellationToken);
    }

    // The policy first, then the PCs: a parent who links the PC again and saves in between fails this save.
    private async Task<PolicyCommitResult> Reset(ChildAccountUnmapped unmapped, CancellationToken cancellationToken)
    {
        var policy = await _policies.FirstOrDefault(
            new PolicyOfChild(unmapped.FamilyId, unmapped.ChildId),
            cancellationToken
        );
        if (policy is null || policy.Devices.All(device => device.DeviceId != unmapped.DeviceId))
            return new PolicyCommitted();

        // Another account of the child, or a new mapping, keeps the PC linked.
        var linked = await _devices.List(unmapped.FamilyId, unmapped.ChildId, cancellationToken);
        if (linked.Contains(unmapped.DeviceId))
            return new PolicyCommitted();

        return await Save(policy, unmapped.DeviceId, cancellationToken);
    }

    private async Task<PolicyCommitResult> Save(
        ChildPolicy policy,
        Guid deviceId,
        CancellationToken cancellationToken
    )
    {
        if (policy.ResetDevice(deviceId, _time.GetUtcNow()).Value is not ChildPolicyVersion version)
            return new PolicyCommitted();

        _versions.Add(version);
        var result = await _commits.Commit(cancellationToken);
        if (result.Value is PolicyCommitted)
            Log(policy, deviceId);
        return result;
    }

    private void Log(ChildPolicy policy, Guid deviceId) =>
        _logger.LogInformation(
            "Reset the limit of device {DeviceId} for child {ChildId} in policy version {Version}.",
            deviceId,
            policy.ChildId,
            policy.Version
        );
}
