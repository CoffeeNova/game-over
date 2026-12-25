namespace GameOver.Windows.Application.Time;

// Nothing here commits: the caller calls IUnitOfWork.SaveChanges after all changes of the operation.
internal interface ITimeKeeping
{
    Task Restore(CancellationToken cancellationToken);

    Task RememberNow(CancellationToken cancellationToken);

    Task Synchronize(DateTimeOffset serverTime, string timeZoneId, CancellationToken cancellationToken);
}
