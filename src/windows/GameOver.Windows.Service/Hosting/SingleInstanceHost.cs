namespace GameOver.Windows.Service.Hosting;

internal sealed class StartedHost : IDisposable
{
    private readonly SingleInstanceLock _instanceLock;

    public StartedHost(IHost host, SingleInstanceLock instanceLock)
    {
        Host = host;
        _instanceLock = instanceLock;
    }

    public IHost Host { get; }

    public void Dispose()
    {
        Host.Dispose();
        _instanceLock.Dispose();
    }
}
