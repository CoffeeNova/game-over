using GameOver.Windows.Application.Accounting;
using GameOver.Windows.Application.Sessions;
using GameOver.Windows.UnitTests.Time;
using Microsoft.Extensions.Logging.Testing;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Accounting;

internal sealed class MeterFixture
{
    private readonly ISessionTracker _sessions = Substitute.For<ISessionTracker>();
    private readonly FakeUnbiasedClock _clock = new();
    private readonly UsageMeter _meter;

    public MeterFixture()
    {
        SetSessions();
        SetStateAge(TimeSpan.Zero);
        _meter = new UsageMeter(_sessions, _clock, Logger);
    }

    public static UserSession ActiveA { get; } = new(1, SidA, IsActiveConsole: true, IsLocked: false);

    public static UserSession ActiveB { get; } = new(2, SidB, IsActiveConsole: true, IsLocked: false);

    public FakeLogger<UsageMeter> Logger { get; } = new();

    public void SetSessions(params UserSession[] sessions) => _sessions.Current.Returns(sessions);

    public void SetStateAge(TimeSpan? age) => _sessions.StateAge.Returns(age);

    public UsageReading MeasureAfter(TimeSpan time)
    {
        _clock.Advance(time);
        return Measure();
    }

    // Both children are controlled.
    public UsageReading Measure() => _meter.Measure(new HashSet<string> { SidA, SidB });

    public void Reset() => _meter.Reset();
}
