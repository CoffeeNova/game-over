using GameOver.BuildingBlocks.Domain;
using GameOver.Shared.Policy.Limits;

namespace GameOver.Policies.Domain.Limits;

// Devices holds only PCs with a limited day, sorted by ID, so that equal policies compare as equal.
public sealed class ChildPolicy : AggregateRoot, IFamilyOwned
{
    private ChildPolicy() { }

    public Guid FamilyId { get; private set; }

    public Guid ChildId { get; private set; }

    public int Version { get; private set; }

    public DailyLimits Shared { get; private set; } = DailyLimits.Unlimited;

    public IReadOnlyList<DeviceLimits> Devices { get; private set; } = [];

    public static ChildPolicy Create(Guid familyId, Guid childId) => new() { FamilyId = familyId, ChildId = childId };

    public DailyLimits For(Guid deviceId) =>
        Devices.FirstOrDefault(device => device.DeviceId == deviceId)?.Limits ?? DailyLimits.Unlimited;

    public PolicyChangeResult Replace(
        DailyLimits shared,
        IReadOnlyList<DeviceLimits> devices,
        Guid parentId,
        DateTimeOffset now
    )
    {
        var limited = Limited(devices);
        if (shared == Shared && limited.SequenceEqual(Devices))
            return new PolicyUnchanged();

        Shared = shared;
        Devices = limited;
        return NewVersion(PolicyChangeReason.ParentEdit, parentId, now);
    }

    public PolicyChangeResult ResetDevice(Guid deviceId, DateTimeOffset now)
    {
        if (Devices.All(device => device.DeviceId != deviceId))
            return new PolicyUnchanged();

        Devices = [.. Devices.Where(device => device.DeviceId != deviceId)];
        return NewVersion(PolicyChangeReason.DeviceUnlinked, changedBy: null, now);
    }

    private static IReadOnlyList<DeviceLimits> Limited(IReadOnlyList<DeviceLimits> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        if (devices.DistinctBy(device => device.DeviceId).Count() != devices.Count)
            throw new ArgumentException("A PC must appear only once.", nameof(devices));

        return [.. devices.Where(device => device.Limits != DailyLimits.Unlimited).OrderBy(device => device.DeviceId)];
    }

    private ChildPolicyVersion NewVersion(PolicyChangeReason reason, Guid? changedBy, DateTimeOffset now)
    {
        Version++;
        return ChildPolicyVersion.Of(this, reason, changedBy, now);
    }
}
