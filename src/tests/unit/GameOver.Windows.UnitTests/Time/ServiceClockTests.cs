using GameOver.Shared.Policy.Days;
using GameOver.Windows.Application.Time;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Windows.UnitTests.Time;

public class ServiceClockTests
{
    private const string Zone = "Europe/Berlin";

    private static readonly DateTimeOffset _device = new(2027, 1, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan _hour = TimeSpan.FromHours(1);

    // 2027-01-03 at 23:59:59 in Berlin.
    private static readonly DateTimeOffset _beforeMidnight = new(2027, 1, 3, 22, 59, 59, TimeSpan.Zero);

    private FakeTimeProvider _time = null!;
    private FakeUptimeClock _uptime = null!;
    private ServiceClock _clock = null!;

    [SetUp]
    public void SetUp()
    {
        _time = new FakeTimeProvider(_device);
        _uptime = new FakeUptimeClock();
        _clock = Clock();
    }

    [Test]
    public void Read_ReturnsDeviceTime_WhenNothingIsKnown()
    {
        // Act
        var reading = _clock.Read();

        // Assert
        reading.Now.ShouldBe(_device);
        reading.IsVerified.ShouldBeFalse();
        reading.Correction.ShouldBeNull();
        reading.Day.Value.ShouldBeOfType<DayUnknown>();
    }

    [Test]
    public void Read_AdvancesWithUptime_WhenTimePasses()
    {
        // Arrange
        _uptime.Advance(TimeSpan.FromHours(8));

        // Act
        var reading = _clock.Read();

        // Assert
        reading.Now.ShouldBe(_device.AddHours(8));
    }

    [Test]
    public void Read_IgnoresDeviceClock_WhenItChangesAfterStart()
    {
        // Arrange
        _time.AdjustTime(_device.AddDays(-2));

        // Act
        var reading = _clock.Read();

        // Assert
        reading.Now.ShouldBe(_device);
    }

    [Test]
    public void Restore_ContinuesFromLastKnownMoment_WhenDeviceClockIsBehind()
    {
        // Act
        _clock.Restore(_device.AddDays(1), Zone);

        // Assert
        var reading = _clock.Read();
        reading.Now.ShouldBe(_device.AddDays(1));
        reading.IsVerified.ShouldBeFalse();
    }

    [Test]
    public void Restore_KeepsDeviceTime_WhenDeviceClockIsAhead()
    {
        // Act
        _clock.Restore(_device.AddDays(-1), Zone);

        // Assert
        _clock.Read().Now.ShouldBe(_device);
    }

    [Test]
    public void Restore_ChangesNothing_WhenTimeIsVerified()
    {
        // Arrange
        _clock.Synchronize(_device, Zone);

        // Act
        _clock.Restore(_device.AddDays(1), "Asia/Tokyo");

        // Assert
        var reading = _clock.Read();
        reading.Now.ShouldBe(_device);
        reading.TimeZoneId.ShouldBe(Zone);
    }

    [Test]
    public void Restore_TakesStoredTimeZone_WhenTimeIsVerifiedWithoutOne()
    {
        // Arrange
        _clock.Synchronize(_device, "Not/AZone");

        // Act
        _clock.Restore(null, Zone);

        // Assert
        _clock.Read().TimeZoneId.ShouldBe(Zone);
    }

    [TestCase(1, -1)]
    [TestCase(-1, 1)]
    public void Synchronize_UsesServerTime_WhenDeviceClockIsWrong(int deviceDaysOff, int correctionDays)
    {
        // Arrange
        _time.AdjustTime(_device.AddDays(deviceDaysOff));
        var clock = Clock();
        _uptime.Advance(_hour);

        // Act
        clock.Synchronize(_device + _hour, Zone);

        // Assert
        var reading = clock.Read();
        reading.Now.ShouldBe(_device + _hour);
        reading.IsVerified.ShouldBeTrue();
        reading.Correction.ShouldBe(TimeSpan.FromDays(correctionDays));
    }

    [Test]
    public void Read_AdvancesFromServerTime_WhenTimePassesAfterSynchronize()
    {
        // Arrange
        _clock.Synchronize(_device.AddDays(1), Zone);
        _uptime.Advance(_hour);

        // Act
        var reading = _clock.Read();

        // Assert
        reading.Now.ShouldBe(_device.AddDays(1) + _hour);
    }

    [Test]
    public void Synchronize_KeepsCorrection_WhenCalledAgain()
    {
        // Arrange
        _clock.Synchronize(_device.AddDays(1), Zone);

        // Act
        _clock.Synchronize(_device.AddDays(1).AddSeconds(3), Zone);

        // Assert
        var reading = _clock.Read();
        reading.Now.ShouldBe(_device.AddDays(1).AddSeconds(3));
        reading.Correction.ShouldBe(TimeSpan.FromDays(1));
    }

    [Test]
    public void Synchronize_ReturnsUtc_WhenServerTimeHasAnOffset()
    {
        // Act
        _clock.Synchronize(_device.ToOffset(TimeSpan.FromHours(3)), Zone);

        // Assert
        _clock.Read().Now.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Test]
    public void Read_ReturnsCurrentDate_WhenLocalMidnightIsAhead()
    {
        // Arrange
        _clock.Synchronize(_beforeMidnight, Zone);

        // Act
        var date = Date(_clock);

        // Assert
        date.ShouldBe(new DateOnly(2027, 1, 3));
    }

    [Test]
    public void Read_ReturnsNextDate_WhenLocalMidnightPasses()
    {
        // Arrange
        _clock.Synchronize(_beforeMidnight, Zone);
        _uptime.Advance(TimeSpan.FromSeconds(1));

        // Act
        var date = Date(_clock);

        // Assert
        date.ShouldBe(new DateOnly(2027, 1, 4));
    }

    [Test]
    public void Synchronize_KeepsPreviousTimeZone_WhenIdIsUnknown()
    {
        // Arrange
        _clock.Synchronize(_device, Zone);

        // Act
        _clock.Synchronize(_device, "Not/AZone");

        // Assert
        var reading = _clock.Read();
        reading.TimeZoneId.ShouldBe(Zone);
        reading.IsVerified.ShouldBeTrue();
    }

    [Test]
    public void Synchronize_LeavesDayUnknown_WhenFirstIdIsUnknown()
    {
        // Act
        _clock.Synchronize(_device, "Not/AZone");

        // Assert
        var reading = _clock.Read();
        reading.TimeZoneId.ShouldBeNull();
        reading.Day.Value.ShouldBeOfType<DayUnknown>();
        reading.IsVerified.ShouldBeTrue();
    }

    [Test]
    public void Read_ReturnsDayUnknown_WhenRestoredTimeZoneIsUnknown()
    {
        // Arrange
        _clock.Restore(null, "Not/AZone");

        // Act
        var reading = _clock.Read();

        // Assert
        reading.Day.Value.ShouldBeOfType<DayUnknown>();
    }

    [Test]
    public void Read_ReturnsSameRunId_WhenCalledTwice()
    {
        // Arrange
        var first = _clock.Read();

        // Act
        var second = _clock.Read();

        // Assert
        second.RunId.ShouldBe(first.RunId);
    }

    [Test]
    public void Read_ReturnsAnotherRunId_WhenItIsAnotherClock()
    {
        // Arrange
        var other = Clock();

        // Act
        var reading = other.Read();

        // Assert
        reading.RunId.ShouldNotBe(_clock.Read().RunId);
    }

    private static DateOnly Date(ServiceClock clock) => clock.Read().Day.Value.ShouldBeOfType<FamilyDay>().Date;

    private ServiceClock Clock() => new(_time, _uptime, new FakeLogger<ServiceClock>());
}
