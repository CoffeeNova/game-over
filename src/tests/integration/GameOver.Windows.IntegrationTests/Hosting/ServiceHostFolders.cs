using GameOver.Windows.Service.Hosting;

namespace GameOver.Windows.IntegrationTests.Hosting;

// Temporary content root (with the required appsettings.json) and a data root that does not exist until a test writes
// the machine file, like a first start before the installer creates it.
internal sealed class ServiceHostFolders : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "gameover-service-" + Guid.NewGuid().ToString("N")
    );

    public ServiceHostFolders()
    {
        Directory.CreateDirectory(ContentRoot);
        WriteAppSettings("{}");
    }

    public ServiceHostPaths Paths => new(DataRoot, ContentRoot);

    public string LogsFolder => Path.Combine(DataRoot, "logs");

    private string ContentRoot => Path.Combine(_root, "content");

    private string DataRoot => Path.Combine(_root, "data");

    public void WriteAppSettings(string json) => File.WriteAllText(Path.Combine(ContentRoot, "appsettings.json"), json);

    public void WriteEnvironmentSettings(string environment, string json) =>
        File.WriteAllText(Path.Combine(ContentRoot, $"appsettings.{environment}.json"), json);

    public void WriteMachineSettings(string json)
    {
        Directory.CreateDirectory(DataRoot);
        File.WriteAllText(Path.Combine(DataRoot, "appsettings.machine.json"), json);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
