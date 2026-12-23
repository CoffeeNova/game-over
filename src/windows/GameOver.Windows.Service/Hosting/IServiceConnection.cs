namespace GameOver.Windows.Service.Hosting;

internal interface IServiceConnection
{
    event EventHandler? SessionChanged;

    CancellationToken StopRequested { get; }

    Task Connect();

    void WaitUntilRunning();

    Task ReportStopped();
}
