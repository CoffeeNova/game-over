namespace GameOver.Windows.Application.Accounting;

public interface IUsageRecorder
{
    /// <summary>Call once, before the first other operation of a run.</summary>
    Task Start(CancellationToken cancellationToken);

    Task Record(CancellationToken cancellationToken);

    Task CloseOpen(CancellationToken cancellationToken);
}
