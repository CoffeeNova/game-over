namespace GameOver.Windows.Application.Accounting;

public interface IUnbiasedClock
{
    /// <summary>Running time of the PC, without sleep and hibernation. Independent of the wall clock.</summary>
    TimeSpan Elapsed { get; }
}
