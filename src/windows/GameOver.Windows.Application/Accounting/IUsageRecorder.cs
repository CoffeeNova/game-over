namespace GameOver.Windows.Application.Accounting;

public interface IUsageRecorder
{
    /// <summary>Repeat until its changes are saved, before the first Record of a run.</summary>
    Task Start(CancellationToken cancellationToken);

    Task Record(CancellationToken cancellationToken);

    Task CloseOpen(CancellationToken cancellationToken);
}
