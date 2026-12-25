using GameOver.BuildingBlocks.Domain;

namespace GameOver.Devices.Domain.Accounts;

// An aggregate of its own, not part of Device: the PC writes the name and admin flag and the parent writes the
// mapping, and neither overwrites the other.
public sealed class DeviceAccount : AggregateRoot, IFamilyOwned
{
    public static readonly TimeSpan RemovedRetention = TimeSpan.FromDays(90);

    private DeviceAccount() { }

    public Guid FamilyId { get; private set; }

    public Guid DeviceId { get; private set; }

    public string Sid { get; private set; } = string.Empty;

    public string? DisplayName { get; private set; }

    public bool IsAdmin { get; private set; }

    public Guid? ChildId { get; private set; }

    public DateTimeOffset? RemovedAt { get; private set; }

    public static DeviceAccount Create(Guid familyId, Guid deviceId, AccountReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var account = new DeviceAccount
        {
            FamilyId = familyId,
            DeviceId = deviceId,
            Sid = report.Sid,
        };
        account.Update(report);
        return account;
    }

    /// <summary>Takes over the reported name and admin flag and clears the removed mark. The mapping stays.</summary>
    public void Update(AccountReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        DisplayName = AccountName.Clean(report.DisplayName);
        IsAdmin = report.IsAdmin;
        RemovedAt = null;
    }

    public void MarkRemoved(DateTimeOffset now) => RemovedAt ??= now;

    public void MapTo(Guid childId) => ChangeChild(childId);

    public void Unmap() => ChangeChild(null);

    private void ChangeChild(Guid? childId)
    {
        if (ChildId is { } previous && previous != childId)
            RaiseDomainEvent(new AccountUnmappedDomainEvent(FamilyId, DeviceId, previous));

        ChildId = childId;
    }
}
