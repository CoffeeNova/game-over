using GameOver.Windows.Application.Sessions;

namespace GameOver.Windows.UnitTests.Sessions;

internal sealed class FakeWindowsSessions : IWindowsSessions
{
    private ReadSessionsResult _result = new SessionReadings([]);

    // Runs inside Read, after the result is captured.
    public Action? DuringRead { get; set; }

    public void Set(params SessionReading[] sessions) => _result = new SessionReadings(sessions);

    public void Fail(int win32Error) => _result = new SessionsUnavailableError(win32Error);

    public ReadSessionsResult Read()
    {
        var result = _result;
        DuringRead?.Invoke();
        return result;
    }
}
