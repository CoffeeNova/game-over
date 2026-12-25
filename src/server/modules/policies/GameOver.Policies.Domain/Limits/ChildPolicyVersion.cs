using GameOver.BuildingBlocks.Domain;
using GameOver.Shared.Policy.Limits;

namespace GameOver.Policies.Domain.Limits;

// The policy as it was from ChangedAt until the next version. Never changed after creation.
public sealed class ChildPolicyVersion : AggregateRoot, IFamilyOwned
{
    private ChildPolicyVersion() { }

    public Guid FamilyId { get; private set; }

    public Guid ChildId { get; private set; }

    public int Version { get; private set; }

    public DailyLimits Shared { get; private set; } = DailyLimits.Unlimited;

    public IReadOnlyList<DeviceLimits> Devices { get; private set; } = [];

    public DateTimeOffset ChangedAt { get; private set; }

    public Guid? ChangedBy { get; private set; }

    public PolicyChangeReason Reason { get; private set; }

    internal static ChildPolicyVersion Of(
        ChildPolicy policy,
        PolicyChangeReason reason,
        Guid? changedBy,
        DateTimeOffset now
    ) =>
        new()
        {
            FamilyId = policy.FamilyId,
            ChildId = policy.ChildId,
            Version = policy.Version,
            Shared = policy.Shared,
            Devices = policy.Devices,
            ChangedAt = now,
            ChangedBy = changedBy,
            Reason = reason,
        };
}
