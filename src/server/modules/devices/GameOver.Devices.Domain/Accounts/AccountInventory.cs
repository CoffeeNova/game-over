using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.Domain.Accounts;

public static class AccountInventory
{
    public const int MaxReported = 50;
    public const int MaxStored = 200;

    /// <summary>
    /// Brings the stored accounts of a device in line with the full list its PC reported. Changes the stored accounts
    /// and names the ones to add and to delete; an invalid list changes nothing.
    /// </summary>
    public static AccountInventoryResult Apply(
        Device device,
        IReadOnlyList<DeviceAccount> stored,
        IReadOnlyList<AccountReport> reported,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(reported);
        if (Validate(reported) is ValidationError invalid)
            return invalid;

        var added = AddOrUpdate(device, stored, reported);
        var removedCount = MarkMissing(stored, reported, now);
        return new AccountInventoryApplied(added, removedCount, Evicted(stored, added.Count));
    }

    private static ReportCheck Validate(IReadOnlyList<AccountReport> reported)
    {
        if (reported.Count is 0 or > MaxReported)
            return new ValidationError([$"The list must have 1 to {MaxReported} accounts."]);
        if (!reported.All(report => AccountSid.IsValid(report.Sid)))
            return new ValidationError(["The list has a SID that is not the SID of a user account."]);
        if (reported.DistinctBy(report => report.Sid, StringComparer.Ordinal).Count() != reported.Count)
            return new ValidationError(["The list has the same account twice."]);

        return new ValidReport();
    }

    private static List<DeviceAccount> AddOrUpdate(
        Device device,
        IReadOnlyList<DeviceAccount> stored,
        IReadOnlyList<AccountReport> reported
    )
    {
        var known = stored.ToDictionary(account => account.Sid, StringComparer.Ordinal);
        var added = new List<DeviceAccount>();
        foreach (var report in reported)
        {
            if (known.TryGetValue(report.Sid, out var account))
                account.Update(report);
            else
                added.Add(DeviceAccount.Create(device.FamilyId, device.Id, report));
        }

        return added;
    }

    private static int MarkMissing(
        IReadOnlyList<DeviceAccount> stored,
        IReadOnlyList<AccountReport> reported,
        DateTimeOffset now
    )
    {
        var present = reported.Select(report => report.Sid).ToHashSet(StringComparer.Ordinal);
        var missing = stored.Where(account => account.RemovedAt is null && !present.Contains(account.Sid)).ToList();
        foreach (var account in missing)
            account.MarkRemoved(now);

        return missing.Count;
    }

    // Only removed accounts are deleted early, unmapped ones first: a PC that keeps reporting new SIDs cannot push out
    // the accounts a parent mapped. A listed account is never removed here, and a list is shorter than MaxStored.
    private static IReadOnlyList<DeviceAccount> Evicted(IReadOnlyList<DeviceAccount> stored, int addedCount)
    {
        var excess = stored.Count + addedCount - MaxStored;
        if (excess <= 0)
            return [];

        return
        [
            .. stored
                .Where(account => account.RemovedAt is not null)
                .OrderBy(account => account.ChildId is not null)
                .ThenBy(account => account.RemovedAt)
                .ThenBy(account => account.Id)
                .Take(excess),
        ];
    }

    private sealed record ValidReport;

    private union ReportCheck(ValidReport, ValidationError);
}

// RemovedCount counts only the accounts this list marked; Evicted are stored accounts to delete now.
public sealed record AccountInventoryApplied(
    IReadOnlyList<DeviceAccount> Added,
    int RemovedCount,
    IReadOnlyList<DeviceAccount> Evicted
);

public union AccountInventoryResult(AccountInventoryApplied, ValidationError);
