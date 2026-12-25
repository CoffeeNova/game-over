namespace GameOver.Windows.Application.Agents;

internal sealed record RestartDelay(int Step, TimeSpan Duration);

internal interface IRestartBackoff
{
    // The caller keeps the last delay, null before the first one, because every agent has its own series.
    RestartDelay Next(RestartDelay? last, TimeSpan runTime);
}
