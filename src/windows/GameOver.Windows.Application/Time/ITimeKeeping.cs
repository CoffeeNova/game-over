namespace GameOver.Windows.Application.Time;

internal interface ITimeKeeping
{
    Task Restore(CancellationToken cancellationToken);

    Task RememberNow(CancellationToken cancellationToken);

    Task Synchronize(DateTimeOffset serverTime, string timeZoneId, CancellationToken cancellationToken);
}
