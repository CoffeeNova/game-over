namespace GameOver.Windows.Application.Accounting;

public interface IUsageRecorder
{
    Task Record(CancellationToken cancellationToken);

    Task CloseOpen(CancellationToken cancellationToken);
}
