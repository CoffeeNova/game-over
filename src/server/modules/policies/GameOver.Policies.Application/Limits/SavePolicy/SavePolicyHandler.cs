using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Contracts.Accounts;
using GameOver.Families.Contracts.Children;
using GameOver.Policies.Application.Limits.Models;
using GameOver.Policies.Domain.Limits;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.Policies.Application.Limits.SavePolicy;

public sealed class SavePolicyHandler : ICommandHandler<SavePolicyCommand, SavePolicyResult>
{
    private readonly IChildProfiles _children;
    private readonly IChildDevices _devices;
    private readonly IRepository<ChildPolicy> _policies;
    private readonly IRepository<ChildPolicyVersion> _versions;
    private readonly IModuleCommits _commits;
    private readonly ISavedPolicyCheck _savedCheck;
    private readonly ICallerContext _caller;
    private readonly TimeProvider _time;
    private readonly ILogger<SavePolicyHandler> _logger;

    public SavePolicyHandler(
        IChildProfiles children,
        IChildDevices devices,
        IRepository<ChildPolicy> policies,
        IRepository<ChildPolicyVersion> versions,
        [FromKeyedServices(PoliciesModule.Key)] IModuleCommits commits,
        ISavedPolicyCheck savedCheck,
        ICallerContext caller,
        TimeProvider time,
        ILogger<SavePolicyHandler> logger
    )
    {
        _children = children;
        _devices = devices;
        _policies = policies;
        _versions = versions;
        _commits = commits;
        _savedCheck = savedCheck;
        _caller = caller;
        _time = time;
        _logger = logger;
    }

    public async ValueTask<SavePolicyResult> Handle(SavePolicyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await _children.FindFamily(command.ChildId, cancellationToken) is not { } familyId)
            return new NotFoundError();

        // The policy first, then the PCs: a change made after the load fails the save on the row version.
        var stored = await _policies.FirstOrDefault(new PolicyOfChild(familyId, command.ChildId), cancellationToken);
        var policy = stored ?? ChildPolicy.Create(familyId, command.ChildId);
        var deviceIds = await _devices.List(familyId, command.ChildId, cancellationToken);
        if (!command.ExpectedTags.Contains(PolicyTag.For(policy.Version, deviceIds), StringComparer.Ordinal))
            return new PolicyChangedError();
        if (!AreSameDevices(command.Devices, deviceIds))
            return OtherDevices();

        return await Change(command, policy, deviceIds, cancellationToken);
    }

    private static bool AreSameDevices(IReadOnlyList<DeviceLimits> devices, IReadOnlyList<Guid> linked) =>
        devices.Count == linked.Count && devices.Select(device => device.DeviceId).ToHashSet().SetEquals(linked);

    private static ValidationError OtherDevices() =>
        new(["The devices must be exactly the PCs of the child, each once."]);

    private async Task<SavePolicyResult> Change(
        SavePolicyCommand command,
        ChildPolicy policy,
        IReadOnlyList<Guid> deviceIds,
        CancellationToken cancellationToken
    )
    {
        var change = policy.Replace(command.Shared, command.Devices, _caller.RequiredParentId, _time.GetUtcNow());
        if (change.Value is not ChildPolicyVersion version)
            return ChildPolicyModel.Of(policy, deviceIds);

        // The first version is the one of a policy that is not stored yet.
        if (version.Version == 1)
            _policies.Add(policy);
        return await Commit(policy, version, deviceIds, cancellationToken);
    }

    private async Task<SavePolicyResult> Commit(
        ChildPolicy policy,
        ChildPolicyVersion version,
        IReadOnlyList<Guid> deviceIds,
        CancellationToken cancellationToken
    )
    {
        _versions.Add(version);
        var committed = await _commits.Commit(cancellationToken);
        if (committed.Value is ConflictError)
            return new PolicyChangedError();

        LogSaved(policy, version);
        var saved = ChildPolicyModel.Of(policy, deviceIds);
        // The change is committed: an aborted request must not skip the check.
        var check = await _savedCheck.Run(policy, CancellationToken.None);
        return check.Value is NotFoundError removed ? removed : saved;
    }

    private void LogSaved(ChildPolicy policy, ChildPolicyVersion version) =>
        _logger.LogInformation(
            "Saved policy version {Version} of child {ChildId} in family {FamilyId}.",
            version.Version,
            policy.ChildId,
            policy.FamilyId
        );
}
