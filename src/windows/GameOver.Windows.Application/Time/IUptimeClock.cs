namespace GameOver.Windows.Application.Time;

public interface IUptimeClock
{
    /// <summary>Time since Windows started, sleep and hibernation included. Independent of the wall clock.</summary>
    TimeSpan Elapsed { get; }
}
