using GameOver.Windows.Application.Data;
using GameOver.Windows.Application.Time;
using GameOver.Windows.Domain.Time;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Windows.UnitTests.Time;

public class TimeKeepingTests
{
    private static readonly DateTimeOffset _device = new(2027, 1, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan _minute = TimeSpan.FromMinutes(1);

    private FakeUptimeClock _uptime = null!;
    private ServiceClock _clock = null!;
    private ClockState _state = null!;
    private IRepository<ClockState> _states = null!;
    private TimeKeeping _keeping = null!;

    private const string Zone = "Europe/Berlin";

    [SetUp]
    public void SetUp()
    {
        _uptime = new FakeUptimeClock();
        _clock = new ServiceClock(new FakeTimeProvider(_device), _uptime, new FakeLogger<ServiceClock>());
        _state = new ClockState();
        _states = Substitute.For<IRepository<ClockState>>();
        _states.GetById(ClockState.SingleId, Arg.Any<CancellationToken>()).Returns(_state);
        _keeping = new TimeKeeping(_clock, _states);
    }

    [Test]
    public async Task RememberNow_WritesMoment_WhenNothingWasStored()
    {
        // Act
        await _keeping.RememberNow(Token);

        // Assert
        _state.LastKnownAt.ShouldBe(_device);
    }

    [Test]
    public async Task RememberNow_WritesMoment_WhenItDiffersByOneMinute()
    {
        // Arrange
        _state.Remember(_device);
        _uptime.Advance(_minute);

        // Act
        await _keeping.RememberNow(Token);

        // Assert
        _state.LastKnownAt.ShouldBe(_device + _minute);
    }

    [Test]
    public async Task RememberNow_WritesNothing_WhenItDiffersByLess()
    {
        // Arrange
        _state.Remember(_device);
        _uptime.Advance(TimeSpan.FromSeconds(59));

        // Act
        await _keeping.RememberNow(Token);

        // Assert
        _state.LastKnownAt.ShouldBe(_device);
    }

    [Test]
    public async Task RememberNow_MovesMomentBack_WhenServerTimeIsBehind()
    {
        // Arrange
        _state.Remember(_device.AddDays(1));
        _clock.Synchronize(_device, Zone);

        // Act
        await _keeping.RememberNow(Token);

        // Assert
        _state.LastKnownAt.ShouldBe(_device);
    }

    [Test]
    public async Task RememberNow_KeepsMoment_WhenUnverifiedTimeIsBehind()
    {
        // Arrange
        _state.Remember(_device.AddYears(1));

        // Act
        await _keeping.RememberNow(Token);

        // Assert
        _state.LastKnownAt.ShouldBe(_device.AddYears(1));
    }

    [Test]
    public async Task RememberNow_KeepsTimeZone_WhenStateWasNotRestored()
    {
        // Arrange
        _state.SetTimeZone(Zone);

        // Act
        await _keeping.RememberNow(Token);

        // Assert
        _state.TimeZoneId.ShouldBe(Zone);
    }

    [Test]
    public async Task RememberNow_Throws_WhenStateRowIsMissing()
    {
        // Arrange
        _states.GetById(ClockState.SingleId, Arg.Any<CancellationToken>()).Returns((ClockState?)null);

        // Act and Assert
        await Should.ThrowAsync<InvalidOperationException>(() => _keeping.RememberNow(Token));
    }

    [Test]
    public async Task Restore_RestoresClock_WhenStateIsStored()
    {
        // Arrange
        _state.Remember(_device.AddDays(1));
        _state.SetTimeZone(Zone);

        // Act
        await _keeping.Restore(Token);

        // Assert
        var reading = _clock.Read();
        reading.Now.ShouldBe(_device.AddDays(1));
        reading.TimeZoneId.ShouldBe(Zone);
    }

    [Test]
    public async Task Synchronize_StoresServerTimeAndTimeZone_WhenTheyDifferByLessThanOneMinute()
    {
        // Arrange
        _state.Remember(_device);

        // Act
        await _keeping.Synchronize(_device.AddSeconds(-3), Zone, Token);

        // Assert
        _state.LastKnownAt.ShouldBe(_device.AddSeconds(-3));
        _state.TimeZoneId.ShouldBe(Zone);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Synchronize_KeepsStoredTimeZone_WhenIdIsUnknown(bool isRestored)
    {
        // Arrange
        _state.SetTimeZone(Zone);
        if (isRestored)
            await _keeping.Restore(Token);

        // Act
        await _keeping.Synchronize(_device, "Not/AZone", Token);

        // Assert
        _state.TimeZoneId.ShouldBe(Zone);
        _state.LastKnownAt.ShouldBe(_device);
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;
}
