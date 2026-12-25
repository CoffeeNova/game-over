using GameOver.Policies.Domain.Limits;
using GameOver.Shared.Policy.Limits;

namespace GameOver.Policies.UnitTests.Limits;

public sealed class ChildPolicyTests
{
    private readonly Guid _familyId = Guid.NewGuid();
    private readonly Guid _childId = Guid.NewGuid();
    private readonly Guid _parentId = Guid.NewGuid();
    private readonly Guid _laptop = new("00000000-0000-0000-0000-000000000001");
    private readonly Guid _desktop = new("00000000-0000-0000-0000-000000000002");
    private readonly DateTimeOffset _now = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private ChildPolicy _policy = null!;

    [SetUp]
    public void SetUp() => _policy = ChildPolicy.Create(_familyId, _childId);

    [Test]
    public void Replace_CreatesVersion_WhenLimitsDiffer()
    {
        // Act
        var result = _policy.Replace(EveryDay(120), [new(_laptop, EveryDay(60))], _parentId, _now);

        // Assert
        var version = result.Value.ShouldBeOfType<ChildPolicyVersion>();
        version.FamilyId.ShouldBe(_familyId);
        version.ChildId.ShouldBe(_childId);
        version.Version.ShouldBe(1);
        version.Shared.ShouldBe(EveryDay(120));
        version.Devices.ShouldBe([new(_laptop, EveryDay(60))]);
        version.ChangedAt.ShouldBe(_now);
        version.ChangedBy.ShouldBe(_parentId);
        version.Reason.ShouldBe(PolicyChangeReason.ParentEdit);
        _policy.Version.ShouldBe(1);
    }

    [Test]
    public void Replace_CreatesNextVersion_WhenPolicyWasChangedBefore()
    {
        // Arrange
        _policy.Replace(EveryDay(120), [], _parentId, _now);

        // Act
        var result = _policy.Replace(EveryDay(90), [], _parentId, _now);

        // Assert
        result.Value.ShouldBeOfType<ChildPolicyVersion>().Version.ShouldBe(2);
    }

    [Test]
    public void Replace_ReturnsUnchanged_WhenLimitsAreEqual()
    {
        // Arrange
        _policy.Replace(EveryDay(120), [new(_laptop, EveryDay(60)), new(_desktop, EveryDay(30))], _parentId, _now);

        // Act
        var result = _policy.Replace(
            EveryDay(120),
            [new(_desktop, EveryDay(30)), new(_laptop, EveryDay(60))],
            _parentId,
            _now
        );

        // Assert
        result.Value.ShouldBeOfType<PolicyUnchanged>();
        _policy.Version.ShouldBe(1);
    }

    [Test]
    public void Replace_ReturnsUnchanged_WhenNewPolicyIsUnlimited()
    {
        // Act
        var result = _policy.Replace(
            DailyLimits.Unlimited,
            [new(_laptop, DailyLimits.Unlimited)],
            _parentId,
            _now
        );

        // Assert
        result.Value.ShouldBeOfType<PolicyUnchanged>();
        _policy.Version.ShouldBe(0);
    }

    [Test]
    public void Replace_DropsDevice_WhenAllDaysAreUnlimited()
    {
        // Act
        _policy.Replace(EveryDay(120), [new(_laptop, DailyLimits.Unlimited)], _parentId, _now);

        // Assert
        _policy.Devices.ShouldBeEmpty();
        _policy.For(_laptop).ShouldBe(DailyLimits.Unlimited);
    }

    [Test]
    public void Replace_DropsStoredDevice_WhenItIsNotInTheList()
    {
        // Arrange
        _policy.Replace(DailyLimits.Unlimited, [new(_laptop, EveryDay(60))], _parentId, _now);

        // Act
        _policy.Replace(DailyLimits.Unlimited, [new(_desktop, EveryDay(30))], _parentId, _now);

        // Assert
        _policy.Devices.ShouldBe([new(_desktop, EveryDay(30))]);
    }

    [Test]
    public void Replace_KeepsEarlierVersion_WhenPolicyChangesAgain()
    {
        // Arrange
        var first = _policy.Replace(EveryDay(120), [new(_laptop, EveryDay(60))], _parentId, _now);

        // Act
        _policy.Replace(EveryDay(10), [], _parentId, _now);

        // Assert
        var version = first.Value.ShouldBeOfType<ChildPolicyVersion>();
        version.Shared.ShouldBe(EveryDay(120));
        version.Devices.ShouldBe([new(_laptop, EveryDay(60))]);
    }

    [Test]
    public void Replace_Throws_WhenDeviceIsRepeated()
    {
        // Act and Assert
        Should.Throw<ArgumentException>(() =>
            _policy.Replace(
                DailyLimits.Unlimited,
                [new(_laptop, EveryDay(60)), new(_laptop, EveryDay(30))],
                _parentId,
                _now
            )
        );
    }

    [Test]
    public void ResetDevice_CreatesVersion_WhenDeviceHasLimit()
    {
        // Arrange
        _policy.Replace(EveryDay(120), [new(_laptop, EveryDay(60)), new(_desktop, EveryDay(30))], _parentId, _now);

        // Act
        var result = _policy.ResetDevice(_laptop, _now.AddHours(1));

        // Assert
        var version = result.Value.ShouldBeOfType<ChildPolicyVersion>();
        version.Version.ShouldBe(2);
        version.Shared.ShouldBe(EveryDay(120));
        version.Devices.ShouldBe([new(_desktop, EveryDay(30))]);
        version.ChangedAt.ShouldBe(_now.AddHours(1));
        version.ChangedBy.ShouldBeNull();
        version.Reason.ShouldBe(PolicyChangeReason.DeviceUnlinked);
        _policy.Devices.ShouldBe([new(_desktop, EveryDay(30))]);
    }

    [Test]
    public void ResetDevice_ReturnsUnchanged_WhenDeviceHasNoLimit()
    {
        // Arrange
        _policy.Replace(EveryDay(120), [new(_desktop, EveryDay(30))], _parentId, _now);

        // Act
        var result = _policy.ResetDevice(_laptop, _now);

        // Assert
        result.Value.ShouldBeOfType<PolicyUnchanged>();
        _policy.Version.ShouldBe(1);
    }

    private static DailyLimits EveryDay(int minutes) =>
        DailyLimits.Create(minutes, minutes, minutes, minutes, minutes, minutes, minutes);
}
