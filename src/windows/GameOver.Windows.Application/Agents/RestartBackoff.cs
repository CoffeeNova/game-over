namespace GameOver.Windows.Application.Agents;

internal sealed class RestartBackoff : IRestartBackoff
{
    private static readonly TimeSpan[] _delays =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
    ];
    private static readonly TimeSpan _stableRun = TimeSpan.FromSeconds(60);

    public RestartDelay Next(RestartDelay? last, TimeSpan runTime)
    {
        var step = last is null || runTime >= _stableRun ? 0 : Math.Min(last.Step + 1, _delays.Length - 1);
        return new RestartDelay(step, _delays[step]);
    }
}
