using GameOver.Shared.Policy.Days;
using GameOver.Shared.Policy.Limits;
using static GameOver.Shared.Policy.UnitTests.Limits.DailyLimitInputBuilder;

namespace GameOver.Shared.Policy.UnitTests.Limits;

internal sealed class DailyLimitEngineTests
{
    // Monday 120 minutes, Sunday 10 minutes, other days unlimited.
    private static readonly DailyLimits _mondayAndSunday = DailyLimits.Create(120, null, null, null, null, null, 10);

    [Test]
    public void Evaluate_ReturnsUnlimited_WhenBothLimitsAreUnlimited()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder().WithUsage(Laptop, 50_000);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.ShouldBe(new DailyLimitEvaluation(true, null, new DateOnly(2027, 1, 4), Utc(2027, 1, 4, 23)));
    }

    [Test]
    public void Evaluate_ReturnsUnlimited_WhenBothLimitsAreUnlimitedAndGrantsExist()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder().WithGrant(30, null).WithGrant(30, Laptop);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBeNull();
        evaluation.AllowedNow.ShouldBeTrue();
    }

    [Test]
    public void Evaluate_UsesLimitOfLocalWeekday_WhenUtcDateDiffers()
    {
        // Arrange: UTC Sunday 23:30 is Monday 00:30 in Berlin.
        var builder = new DailyLimitInputBuilder()
            .WithDeviceLimits(_mondayAndSunday)
            .At(new DateTimeOffset(2027, 1, 3, 23, 30, 0, TimeSpan.Zero));

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(7200);
        evaluation.LocalDate.ShouldBe(new DateOnly(2027, 1, 4));
    }

    [Test]
    public void Evaluate_UsesNewDay_WhenNowIsLocalMidnight()
    {
        // Arrange: 00:00 Monday in Berlin.
        var builder = new DailyLimitInputBuilder().WithDeviceLimits(_mondayAndSunday).At(Utc(2027, 1, 3, 23));

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.ShouldBe(new DailyLimitEvaluation(true, 7200, new DateOnly(2027, 1, 4), Utc(2027, 1, 4, 23)));
    }

    [Test]
    public void Evaluate_UsesPreviousDay_WhenNowIsOneTickBeforeLocalMidnight()
    {
        // Arrange: one tick before 00:00 Monday in Berlin, so still Sunday.
        var builder = new DailyLimitInputBuilder()
            .WithDeviceLimits(_mondayAndSunday)
            .At(Utc(2027, 1, 3, 23).AddTicks(-1));

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.ShouldBe(new DailyLimitEvaluation(true, 600, new DateOnly(2027, 1, 3), Utc(2027, 1, 3, 23)));
    }

    [Test]
    public void Evaluate_KeepsFullLimit_WhenDayIs23Hours()
    {
        // Arrange: Sunday 2027-03-28, DST starts in Berlin; 12:00 local.
        var builder = new DailyLimitInputBuilder().WithDeviceLimit(1440).At(Utc(2027, 3, 28, 10));

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(86_400);
        evaluation.NextDayStart.ShouldBe(Utc(2027, 3, 28, 22));
    }

    [Test]
    public void Evaluate_ReturnsNextDayStart_WhenNowIsOnDstDay()
    {
        // Arrange: Sunday 2027-10-31, DST ends in Berlin; 13:00 local.
        var builder = new DailyLimitInputBuilder().At(Utc(2027, 10, 31, 12));

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.LocalDate.ShouldBe(new DateOnly(2027, 10, 31));
        evaluation.NextDayStart.ShouldBe(Utc(2027, 10, 31, 23));
    }

    [Test]
    public void Evaluate_ReturnsNotAllowed_WhenLimitIsZero()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder().WithDeviceLimit(0);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(0);
        evaluation.AllowedNow.ShouldBeFalse();
    }

    [Test]
    public void Evaluate_ReturnsGrantOnly_WhenLimitIsZeroAndGrantExists()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder().WithDeviceLimit(0).WithGrant(30, Laptop);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(1800);
        evaluation.AllowedNow.ShouldBeTrue();
    }

    [Test]
    public void Evaluate_ReturnsDeviceRemainder_WhenDeviceLimitIsSmaller()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder().WithDeviceLimit(60).WithSharedLimit(120).WithUsage(Laptop, 600);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(3000);
    }

    [Test]
    public void Evaluate_ReturnsSharedRemainder_WhenSharedLimitIsSmaller()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder().WithDeviceLimit(120).WithSharedLimit(60).WithUsage(Laptop, 600);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(3000);
    }

    [Test]
    public void Evaluate_ReturnsSharedRemainder_WhenDeviceLimitIsUnlimited()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder().WithDeviceLimit(null).WithSharedLimit(60).WithUsage(Laptop, 600);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(3000);
    }

    [Test]
    public void Evaluate_ReturnsDeviceRemainder_WhenSharedLimitIsUnlimited()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder().WithDeviceLimit(60).WithSharedLimit(null).WithUsage(Laptop, 600);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(3000);
    }

    [TestCase(120, 1800)] // device side 1800, shared side 1800
    [TestCase(90, 0)] // shared side 0
    public void Evaluate_CountsOtherDevicesAgainstSharedLimitOnly_WhenUsageHasSeveralDevices(int shared, long left)
    {
        // Arrange
        var builder = new DailyLimitInputBuilder()
            .WithDeviceLimit(60)
            .WithSharedLimit(shared)
            .WithUsage(Laptop, 1800)
            .WithUsage(Desktop, 3600);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(left);
        evaluation.AllowedNow.ShouldBe(left > 0);
    }

    [Test]
    public void Evaluate_AddsGrantToBothLimits_WhenGrantIsForAllDevices()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder()
            .WithDeviceLimit(60)
            .WithSharedLimit(60)
            .WithUsage(Laptop, 3600)
            .WithGrant(30, null);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(1800);
    }

    [Test]
    public void Evaluate_AddsGrantToDeviceAndSharedLimit_WhenGrantIsForThisDevice()
    {
        // Arrange: laptop device limit 2 h, shared 2.5 h; laptop used 2 h, desktop 0.5 h.
        DailyLimitInputBuilder Input() =>
            new DailyLimitInputBuilder()
                .WithDeviceLimit(120)
                .WithSharedLimit(150)
                .WithUsage(Laptop, 7200)
                .WithUsage(Desktop, 1800);

        // Act
        var withGrant = Input().WithGrant(60, Laptop).Evaluate();
        var withoutGrant = Input().Evaluate();

        // Assert
        withGrant.SecondsLeft.ShouldBe(3600);
        withoutGrant.SecondsLeft.ShouldBe(0);
        withoutGrant.AllowedNow.ShouldBeFalse();
    }

    [TestCase(60, 0)] // device side 0
    [TestCase(120, 1800)] // device side 3600, shared side 1800
    public void Evaluate_AddsGrantToSharedLimitOnly_WhenGrantIsForAnotherDevice(int device, long left)
    {
        // Arrange
        var builder = new DailyLimitInputBuilder()
            .WithDeviceLimit(device)
            .WithSharedLimit(60)
            .WithUsage(Laptop, 3600)
            .WithGrant(30, Desktop);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(left);
    }

    [TestCase(0, 3600)] // device side 3600, shared side (60 + 120) * 60 - 3600 = 7200
    [TestCase(6000, 1200)] // shared side 10800 - 9600 = 1200
    public void Evaluate_SumsGrants_WhenSeveralGrantsTargetDifferentDevices(long desktopUsage, long left)
    {
        // Arrange
        var builder = new DailyLimitInputBuilder()
            .WithDeviceLimit(60)
            .WithSharedLimit(60)
            .WithUsage(Laptop, 3600)
            .WithUsage(Desktop, desktopUsage)
            .WithGrant(60, Laptop)
            .WithGrant(60, Desktop);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(left);
    }

    [Test]
    public void Evaluate_AddsGrantToSharedOnly_WhenDeviceLimitIsUnlimited()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder()
            .WithDeviceLimit(null)
            .WithSharedLimit(60)
            .WithUsage(Laptop, 3600)
            .WithGrant(30, Laptop);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(1800);
    }

    [Test]
    public void Evaluate_ReturnsZeroAndNotAllowed_WhenUsageExceedsLimit()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder().WithDeviceLimit(60).WithUsage(Laptop, 5000);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(0);
        evaluation.AllowedNow.ShouldBeFalse();
    }

    [Test]
    public void Evaluate_ReturnsZeroAndNotAllowed_WhenUsageEqualsLimit()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder().WithDeviceLimit(60).WithUsage(Laptop, 3600);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(0);
        evaluation.AllowedNow.ShouldBeFalse();
    }

    [TestCase(0, 6_086_400)] // (1440 + 100 000) * 60
    [TestCase(3_000_000_000, 0)]
    public void Evaluate_ComputesInSeconds_WhenValuesExceedIntRange(long usage, long left)
    {
        // Arrange
        var builder = new DailyLimitInputBuilder()
            .WithDeviceLimit(1440)
            .WithSharedLimit(null)
            .WithGrant(100_000, null)
            .WithUsage(Laptop, usage);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(left);
    }

    [Test]
    public void Evaluate_TreatsDeviceAsUnused_WhenUsageHasNoEntryForIt()
    {
        // Arrange
        var builder = new DailyLimitInputBuilder().WithDeviceLimit(60).WithUsage(Desktop, 1800);

        // Act
        var evaluation = builder.Evaluate();

        // Assert
        evaluation.SecondsLeft.ShouldBe(3600);
    }

    [TestCase("Not/AZone")]
    [TestCase("W. Europe Standard Time")]
    public void Evaluate_ReturnsUnknownTimeZone_WhenIdIsNotInTzdb(string timeZoneId)
    {
        // Arrange
        var input = new DailyLimitInputBuilder().InZone(timeZoneId).Build();

        // Act
        var result = DailyLimitEngine.Evaluate(input);

        // Assert
        result.Value.ShouldBeOfType<UnknownTimeZoneError>().TimeZoneId.ShouldBe(timeZoneId);
    }

    [Test]
    public void Evaluate_Throws_WhenUsageIsNegative()
    {
        // Arrange
        var input = new DailyLimitInputBuilder().WithUsage(Laptop, -1).Build();

        // Act
        Action act = () => _ = DailyLimitEngine.Evaluate(input);

        // Assert
        Should.Throw<ArgumentOutOfRangeException>(act);
    }

    [TestCase(0)]
    [TestCase(-5)]
    public void Evaluate_Throws_WhenGrantMinutesAreBelowOne(int minutes)
    {
        // Arrange
        var input = new DailyLimitInputBuilder().WithGrant(minutes, null).Build();

        // Act
        Action act = () => _ = DailyLimitEngine.Evaluate(input);

        // Assert
        Should.Throw<ArgumentOutOfRangeException>(act);
    }

    [Test]
    public void Evaluate_Throws_WhenDeviceRepeatsInUsage()
    {
        // Arrange
        var input = new DailyLimitInputBuilder().WithUsage(Desktop, 10).WithUsage(Desktop, 20).Build();

        // Act
        Action act = () => _ = DailyLimitEngine.Evaluate(input);

        // Assert
        Should.Throw<ArgumentException>(act);
    }

    [Test]
    public void Evaluate_Throws_WhenInputIsNull()
    {
        // Act
        Action act = () => _ = DailyLimitEngine.Evaluate(null!);

        // Assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Test]
    public void Evaluate_Throws_WhenDevicePolicyIsNull()
    {
        // Arrange
        var input = new DailyLimitInputBuilder().Build() with
        {
            Policy = new DailyLimitPolicy(null!, DailyLimits.Unlimited),
        };

        // Act
        Action act = () => _ = DailyLimitEngine.Evaluate(input);

        // Assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Test]
    public void Evaluate_Throws_WhenSharedPolicyIsNull()
    {
        // Arrange
        var input = new DailyLimitInputBuilder().Build() with
        {
            Policy = new DailyLimitPolicy(DailyLimits.Unlimited, null!),
        };

        // Act
        Action act = () => _ = DailyLimitEngine.Evaluate(input);

        // Assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Test]
    public void Evaluate_Throws_WhenUsageContainsNull()
    {
        // Arrange
        var input = new DailyLimitInputBuilder().Build() with { Usage = [null!] };

        // Act
        Action act = () => _ = DailyLimitEngine.Evaluate(input);

        // Assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Test]
    public void Evaluate_Throws_WhenGrantsContainNull()
    {
        // Arrange
        var input = new DailyLimitInputBuilder().Build() with { Grants = [null!] };

        // Act
        Action act = () => _ = DailyLimitEngine.Evaluate(input);

        // Assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Test]
    public void Evaluate_ReturnsEqualResults_WhenCalledTwiceWithSameInput()
    {
        // Arrange
        var input = new DailyLimitInputBuilder()
            .WithDeviceLimit(60)
            .WithSharedLimit(90)
            .WithUsage(Laptop, 1200)
            .WithGrant(15, Desktop)
            .Build();

        // Act
        var first = DailyLimitEngine.Evaluate(input);
        var second = DailyLimitEngine.Evaluate(input);

        // Assert
        second.Value.ShouldBe(first.Value);
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour) =>
        new(year, month, day, hour, 0, 0, TimeSpan.Zero);
}
