namespace GameOver.Windows.Application.Accounting;

// Both methods change intervals without committing: the caller saves the unit of work.
public interface IUsageRecorder
{
    Task<AccountingStatus> Record(CancellationToken cancellationToken);

    Task CloseOpen(CancellationToken cancellationToken);
}
