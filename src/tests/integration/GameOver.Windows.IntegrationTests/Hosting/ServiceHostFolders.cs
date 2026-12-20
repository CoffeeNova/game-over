using System.Net;
using System.Net.Sockets;
using GameOver.Windows.Service.Hosting;

namespace GameOver.Windows.IntegrationTests.Hosting;

// The data root is not created, like a first start before the installer creates it.
internal sealed class ServiceHostFolders : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "gameover-service-" + Guid.NewGuid().ToString("N")
    );

    public ServiceHostFolders()
    {
        Directory.CreateDirectory(ContentRoot);
        File.WriteAllText(
            Path.Combine(ContentRoot, "appsettings.json"),
            $$"""{ "Server": { "BaseUrl": "{{UnreachableServer}}" } }"""
        );
    }

    // A loopback port that was free a moment ago, so the startup check cannot reach anything.
    public static Uri UnreachableServer { get; } = new($"https://127.0.0.1:{FreePort()}");

    public ServiceHostPaths Paths => new(DataRoot, ContentRoot);

    public string LogsFolder => Path.Combine(DataRoot, "logs");

    public Task WriteAppSettings(string json, CancellationToken cancellationToken) =>
        File.WriteAllTextAsync(Path.Combine(ContentRoot, "appsettings.json"), json, cancellationToken);

    public Task WriteEnvironmentSettings(string environment, string json, CancellationToken cancellationToken) =>
        File.WriteAllTextAsync(Path.Combine(ContentRoot, $"appsettings.{environment}.json"), json, cancellationToken);

    public Task WriteMachineSettings(string json, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(DataRoot);
        return File.WriteAllTextAsync(Path.Combine(DataRoot, "appsettings.machine.json"), json, cancellationToken);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string ContentRoot => Path.Combine(_root, "content");

    private string DataRoot => Path.Combine(_root, "data");

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }
}
