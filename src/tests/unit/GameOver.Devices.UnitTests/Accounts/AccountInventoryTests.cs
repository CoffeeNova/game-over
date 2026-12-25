using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class AccountInventoryTests
{
    private const string Sid = "S-1-5-21-1-2-3-1001";
    private const string OtherSid = "S-1-5-21-1-2-3-1002";

    private static readonly DateTimeOffset _now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private readonly Device _device = Device
        .Create(Guid.NewGuid(), Guid.NewGuid(), "PC", DevicePlatform.Windows, "Windows 11", "1.0")
        .Value.ShouldBeOfType<Device>();

    [Test]
    public void Apply_AddsUnmappedAccount_WhenSidIsUnknown()
    {
        // Act
        var applied = Apply([], new AccountReport(Sid, " Masha ", true));

        // Assert
        var account = applied.Added.ShouldHaveSingleItem();
        account.FamilyId.ShouldBe(_device.FamilyId);
        account.DeviceId.ShouldBe(_device.Id);
        account.Sid.ShouldBe(Sid);
        account.DisplayName.ShouldBe("Masha");
        account.IsAdmin.ShouldBeTrue();
        account.ChildId.ShouldBeNull();
        account.RemovedAt.ShouldBeNull();
    }

    [Test]
    public void Apply_UpdatesAndKeepsMapping_WhenSidIsKnown()
    {
        // Arrange
        var childId = Guid.NewGuid();
        var account = Stored(Sid);
        account.MapTo(childId);

        // Act
        var applied = Apply([account], new AccountReport(Sid, "Misha", true));

        // Assert
        applied.Added.ShouldBeEmpty();
        account.DisplayName.ShouldBe("Misha");
        account.IsAdmin.ShouldBeTrue();
        account.ChildId.ShouldBe(childId);
    }

    [Test]
    public void Apply_MarksRemovedAndKeepsMapping_WhenSidIsMissing()
    {
        // Arrange
        var childId = Guid.NewGuid();
        var account = Stored(Sid);
        account.MapTo(childId);

        // Act
        var applied = Apply([account], Report(OtherSid));

        // Assert
        applied.RemovedCount.ShouldBe(1);
        account.RemovedAt.ShouldBe(_now);
        account.ChildId.ShouldBe(childId);
    }

    [Test]
    public void Apply_KeepsFirstRemovalTime_WhenSidIsStillMissing()
    {
        // Arrange
        var account = Removed(Sid, _now.AddDays(-3));

        // Act
        var applied = Apply([account], Report(OtherSid));

        // Assert
        applied.RemovedCount.ShouldBe(0);
        account.RemovedAt.ShouldBe(_now.AddDays(-3));
    }

    [Test]
    public void Apply_RestoresMappedAccount_WhenRemovedSidReturns()
    {
        // Arrange
        var childId = Guid.NewGuid();
        var account = Removed(Sid, _now.AddDays(-3));
        account.MapTo(childId);

        // Act
        Apply([account], Report(Sid));

        // Assert
        account.RemovedAt.ShouldBeNull();
        account.ChildId.ShouldBe(childId);
    }

    [TestCaseSource(nameof(InvalidLists))]
    public void Apply_ReturnsValidationErrorAndChangesNothing_WhenListIsInvalid(AccountReport[] reported)
    {
        // Arrange
        var account = Stored(Sid);

        // Act
        var result = AccountInventory.Apply(_device, [account], reported, _now);

        // Assert
        var error = result.Value.ShouldBeOfType<ValidationError>();
        account.RemovedAt.ShouldBeNull();
        account.DisplayName.ShouldBe("Masha");
        account.IsAdmin.ShouldBeFalse();
        foreach (var message in error.Errors)
        {
            message.ShouldNotContain("S-1-");
            message.ShouldNotContain("Secret");
        }
    }

    [Test]
    public void Apply_EvictsNothing_WhenStoredAccountsReachCap()
    {
        // Arrange
        var stored = RemovedAccounts(199);

        // Act
        var applied = Apply(stored, Report(Sid));

        // Assert
        applied.Evicted.ShouldBeEmpty();
    }

    [Test]
    public void Apply_EvictsLongestRemovedUnmapped_WhenCapIsExceeded()
    {
        // Arrange
        var mapped = Removed(OtherSid, _now.AddDays(-80));
        mapped.MapTo(Guid.NewGuid());
        var oldest = Removed(Numbered(500), _now.AddDays(-50));
        DeviceAccount[] stored = [mapped, .. RemovedAccounts(198), oldest];

        // Act
        var applied = Apply(stored, Report(Sid));

        // Assert
        applied.Evicted.ShouldBe([oldest]);
    }

    [Test]
    public void Apply_EvictsLongestRemovedMapped_WhenNoUnmappedIsLeft()
    {
        // Arrange
        var oldest = Removed(Numbered(500), _now.AddDays(-50));
        DeviceAccount[] stored = [.. RemovedAccounts(199), oldest];
        foreach (var account in stored)
            account.MapTo(Guid.NewGuid());

        // Act
        var applied = Apply(stored, Report(Sid));

        // Assert
        applied.Evicted.ShouldBe([oldest]);
    }

    [Test]
    public void Apply_KeepsReturningAccount_WhenCapIsExceeded()
    {
        // Arrange
        var returning = Removed(Sid, _now.AddDays(-80));
        var next = Removed(Numbered(500), _now.AddDays(-50));
        DeviceAccount[] stored = [returning, next, .. RemovedAccounts(198)];

        // Act
        var applied = Apply(stored, Report(Sid), Report(OtherSid));

        // Assert
        applied.Evicted.ShouldBe([next]);
    }

    private static IEnumerable<TestCaseData> InvalidLists()
    {
        var valid = new AccountReport(Sid, "Secret", true);
        yield return Case("Empty", []);
        yield return Case("TooLong", [.. Enumerable.Range(0, 51).Select(index => Report(Numbered(index)))]);
        yield return Case("Duplicate", [valid, valid]);
        yield return Case("InvalidSid", [valid, new AccountReport("S-1-5-18", "Secret", true)]);
    }

    private static TestCaseData Case(string name, AccountReport[] reported) =>
        new TestCaseData(arg: reported).SetArgDisplayNames(name);

    private static string Numbered(int index) => $"S-1-5-21-9-9-9-{index}";

    private static AccountReport Report(string sid) => new(sid, "Masha", false);

    private DeviceAccount Stored(string sid) => DeviceAccount.Create(_device.FamilyId, _device.Id, Report(sid));

    private DeviceAccount Removed(string sid, DateTimeOffset removedAt)
    {
        var account = Stored(sid);
        account.MarkRemoved(removedAt);
        return account;
    }

    private DeviceAccount[] RemovedAccounts(int count) =>
        [.. Enumerable.Range(0, count).Select(index => Removed(Numbered(index), _now.AddDays(-1)))];

    private AccountInventoryApplied Apply(IReadOnlyList<DeviceAccount> stored, params AccountReport[] reported) =>
        AccountInventory.Apply(_device, stored, reported, _now).Value.ShouldBeOfType<AccountInventoryApplied>();
}
