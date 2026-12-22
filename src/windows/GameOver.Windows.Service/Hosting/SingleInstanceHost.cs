namespace GameOver.Windows.Service.Hosting;

internal sealed class SingleInstanceHost : IDisposable
{
    private readonly SingleInstanceLock _instanceLock;

    public SingleInstanceHost(IHost host, SingleInstanceLock instanceLock)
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
