using GameOver.Windows.Application.Sessions;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Windows.UnitTests.Sessions;

internal sealed class TrackerFixture
{
    public TrackerFixture()
    {
        Tracker = new SessionTracker(Reader, Logger);
    }

    public FakeSessionReader Reader { get; } = new();

    public FakeLogger<SessionTracker> Logger { get; } = new();

    public SessionTracker Tracker { get; }

    public IReadOnlyList<UserSession> Read(params SessionReading[] sessions)
    {
        Reader.Set(sessions);
        Tracker.Refresh();
        return Tracker.Current;
    }
}
