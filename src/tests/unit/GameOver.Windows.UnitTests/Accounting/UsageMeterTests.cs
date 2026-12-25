using GameOver.Windows.Application.Accounting;
using GameOver.Windows.Application.Sessions;
using static GameOver.Windows.UnitTests.Accounting.MeterFixture;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Accounting;

public class UsageMeterTests
{
    private static readonly TimeSpan _step = TimeSpan.FromSeconds(5);

    private MeterFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new MeterFixture();

    [Test]
    public void Measure_ReturnsNoGap_WhenAccountStartsCounting()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);

        // Act
        var reading = _fixture.Measure();

        // Assert
        reading.ShouldBe(new Counting(SidA, null));
    }

    [Test]
    public void Measure_ReturnsGap_WhenSameAccountStillCounts()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.Measure();

        // Act
        var reading = _fixture.MeasureAfter(_step);

        // Assert
        reading.ShouldBe(new Counting(SidA, _step));
    }

    [Test]
    public void Measure_ReturnsZeroGap_WhenNoTimePassed()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.Measure();

        // Act
        var reading = _fixture.Measure();

        // Assert
        reading.ShouldBe(new Counting(SidA, TimeSpan.Zero));
    }

    [Test]
    public void Measure_ReturnsNotCounting_WhenAccountIsNotControlled() =>
        AssertNotCounting(new UserSession(1, "S-1-5-21-1-1-1-500", IsActiveConsole: true, IsLocked: false));

    [Test]
    public void Measure_ReturnsNotCounting_WhenSessionIsLocked() => AssertNotCounting(ActiveA with { IsLocked = true });

    [Test]
    public void Measure_ReturnsNotCounting_WhenSessionIsNotActiveConsole() =>
        AssertNotCounting(ActiveA with { IsActiveConsole = false });

    [Test]
    public void Measure_ReturnsNotCounting_WhenNobodyIsSignedIn() => AssertNotCounting();

    [Test]
    public void Measure_ReturnsNoGap_WhenSessionWasLockedBetween()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.Measure();
        _fixture.SetSessions(ActiveA with { IsLocked = true });
        _fixture.MeasureAfter(_step);
        _fixture.SetSessions(ActiveA);

        // Act
        var reading = _fixture.MeasureAfter(_step);

        // Assert
        reading.ShouldBe(new Counting(SidA, null));
    }

    [Test]
    public void Measure_ReturnsNoGap_WhenAnotherChildTakesTheConsole()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.Measure();
        _fixture.SetSessions(ActiveA with { IsActiveConsole = false }, ActiveB);

        // Act
        var reading = _fixture.MeasureAfter(_step);

        // Assert
        reading.ShouldBe(new Counting(SidB, null));
    }

    [Test]
    public void Measure_ReturnsGap_WhenGapIsThirtySeconds()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.Measure();

        // Act
        var reading = _fixture.MeasureAfter(TimeSpan.FromSeconds(30));

        // Assert
        reading.ShouldBe(new Counting(SidA, TimeSpan.FromSeconds(30)));
    }

    [Test]
    public void Measure_ReturnsNoGap_WhenGapIsAboveThirtySeconds()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.Measure();

        // Act
        var reading = _fixture.MeasureAfter(TimeSpan.FromSeconds(31));

        // Assert
        reading.ShouldBe(new Counting(SidA, null));
    }

    [Test]
    public void Measure_ReturnsNoGap_WhenPcSleptOverThirtySeconds()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.Measure();
        _fixture.Sleep(TimeSpan.FromSeconds(26));

        // Act
        var reading = _fixture.MeasureAfter(_step);

        // Assert
        reading.ShouldBe(new Counting(SidA, null));
    }

    [Test]
    public void Measure_ReturnsGap_WhenPcSleptBriefly()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.Measure();
        _fixture.Sleep(TimeSpan.FromSeconds(25));

        // Act
        var reading = _fixture.MeasureAfter(_step);

        // Assert
        reading.ShouldBe(new Counting(SidA, _step));
    }

    [Test]
    public void Measure_ReturnsSessionsUnknown_WhenNothingWasRead()
    {
        // Arrange
        _fixture.SetStateAge(null);

        // Act
        var reading = _fixture.Measure();

        // Assert
        reading.ShouldBe(new SessionsUnknown());
    }

    [Test]
    public void Measure_ReturnsCounting_WhenStateIsTwoMinutesOld()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.SetStateAge(TimeSpan.FromMinutes(2));

        // Act
        var reading = _fixture.Measure();

        // Assert
        reading.ShouldBe(new Counting(SidA, null));
    }

    [Test]
    public void Measure_ReturnsSessionsUnknown_WhenStateIsOlderThanTwoMinutes()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.SetStateAge(TimeSpan.FromMinutes(2) + TimeSpan.FromTicks(1));

        // Act
        var reading = _fixture.Measure();

        // Assert
        reading.ShouldBe(new SessionsUnknown());
    }

    [Test]
    public void Measure_ReturnsNoGap_WhenStateWasUnknownBetween()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.Measure();
        _fixture.SetStateAge(TimeSpan.FromMinutes(3));
        _fixture.MeasureAfter(_step);
        _fixture.SetStateAge(TimeSpan.Zero);

        // Act
        var reading = _fixture.MeasureAfter(_step);

        // Assert
        reading.ShouldBe(new Counting(SidA, null));
    }

    [Test]
    public void Measure_CountsOnce_WhenAccountHasTwoSessions()
    {
        // Arrange
        _fixture.SetSessions(ActiveA, ActiveA with { SessionId = 3, IsActiveConsole = false });
        _fixture.Measure();

        // Act
        var reading = _fixture.MeasureAfter(_step);

        // Assert
        reading.ShouldBe(new Counting(SidA, _step));
    }

    [Test]
    public void Measure_ReturnsNoGap_WhenMeterWasReset()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);
        _fixture.Measure();
        _fixture.Reset();

        // Act
        var reading = _fixture.MeasureAfter(_step);

        // Assert
        reading.ShouldBe(new Counting(SidA, null));
    }

    private void AssertNotCounting(params UserSession[] sessions)
    {
        // Arrange
        _fixture.SetSessions(sessions);

        // Act
        var reading = _fixture.Measure();

        // Assert
        reading.ShouldBe(new NotCounting());
    }
}
