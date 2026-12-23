namespace GameOver.Windows.Application.Agents;

internal sealed class RestartBackoff
{
    private static readonly TimeSpan[] _delays =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
    ];
    private static readonly TimeSpan _stableRun = TimeSpan.FromSeconds(60);
    private int _next;

    public TimeSpan Next(TimeSpan runTime)
    {
        if (runTime >= _stableRun)
            _next = 0;

        var delay = _delays[_next];
        _next = Math.Min(_next + 1, _delays.Length - 1);
        return delay;
    }
}
