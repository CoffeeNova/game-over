using System.Net;
using System.Net.Sockets;
using GameOver.Windows.Service.Hosting;
using Microsoft.Data.Sqlite;

namespace GameOver.Windows.IntegrationTests.Hosting;

// The data root is created, as the service startup does before the host is built.
internal sealed class ServiceHostFolders : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "gameover-service-" + Guid.NewGuid().ToString("N")
    );

    public ServiceHostFolders()
    {
        Directory.CreateDirectory(ContentRoot);
        Directory.CreateDirectory(DataRoot);
        File.WriteAllText(
            Path.Combine(ContentRoot, "appsettings.json"),
            $$"""{ "Server": { "BaseUrl": "{{UnreachableServer}}" } }"""
        );
    }

    // A loopback port that was free a moment ago, so the startup check cannot reach anything.
    public static Uri UnreachableServer { get; } = new($"https://127.0.0.1:{FreePort()}");

    // The agent does not exist, so a host test never starts or ends an agent installed on this PC.
    public ServiceHostPaths Paths =>
        new(DataRoot, ContentRoot, Path.Combine(_root, "agent", "GameOver.Windows.Agent.exe"));

    public string LogsFolder => Path.Combine(DataRoot, "logs");

    public Task WriteAppSettings(string json, CancellationToken cancellationToken) =>
        File.WriteAllTextAsync(Path.Combine(ContentRoot, "appsettings.json"), json, cancellationToken);

    public Task WriteEnvironmentSettings(string environment, string json, CancellationToken cancellationToken) =>
        File.WriteAllTextAsync(Path.Combine(ContentRoot, $"appsettings.{environment}.json"), json, cancellationToken);

    public Task WriteMachineSettings(string json, CancellationToken cancellationToken) =>
        File.WriteAllTextAsync(Path.Combine(DataRoot, "appsettings.machine.json"), json, cancellationToken);

    // A started host leaves pooled connections to the local database, which keep the file open.
    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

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
