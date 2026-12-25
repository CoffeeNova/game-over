using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Contracts.Accounts;
using GameOver.Families.Contracts.Children;
using GameOver.Policies.Application.Limits.RemovePolicy;
using GameOver.Policies.Application.Limits.ResetUnlinkedDevice;
using GameOver.Policies.Domain.Limits;

namespace GameOver.Policies.Application.Limits.SavePolicy;

// A removal or an unlink that ran during the save may have handled its event before the saved rows were visible.
// One that runs after this check sees them.
internal sealed class SavedPolicyCheck : ISavedPolicyCheck
{
    private readonly IChildProfiles _children;
    private readonly IChildDevices _devices;
    private readonly IPolicyRemoval _removal;
    private readonly IUnlinkedDeviceReset _reset;

    public SavedPolicyCheck(
        IChildProfiles children,
        IChildDevices devices,
        IPolicyRemoval removal,
        IUnlinkedDeviceReset reset
    )
    {
        _children = children;
        _devices = devices;
        _removal = removal;
        _reset = reset;
    }

    public async Task<SavedPolicyResult> Run(ChildPolicy policy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (await _children.FindFamily(policy.ChildId, cancellationToken) is null)
        {
            await _removal.Remove(policy.FamilyId, policy.ChildId, cancellationToken);
            return new NotFoundError();
        }

        await ResetUnlinked(policy, cancellationToken);
        return new SavedPolicyKept();
    }

    private async Task ResetUnlinked(ChildPolicy policy, CancellationToken cancellationToken)
    {
        var linked = await _devices.List(policy.FamilyId, policy.ChildId, cancellationToken);
        var unlinked = policy.Devices.Select(device => device.DeviceId).Except(linked).ToList();
        foreach (var deviceId in unlinked)
            await _reset.Reset(policy.FamilyId, policy.ChildId, deviceId, cancellationToken);
    }
}
