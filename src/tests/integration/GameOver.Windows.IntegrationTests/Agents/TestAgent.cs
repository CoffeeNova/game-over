using System.Diagnostics;

namespace GameOver.Windows.IntegrationTests.Agents;

// A copy of cmd.exe that waits for input, so it runs until it is ended.
internal sealed class TestAgent : IDisposable
{
    public const string FileName = "GameOver.TestAgent.exe";

    private TestAgent(string path, Process process)
    {
        Path = path;
        Process = process;
    }

    public string Path { get; }

    public Process Process { get; }

    public static string Install(string folder)
    {
        var path = System.IO.Path.Combine(folder, FileName);
        File.Copy(System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe"), path);
        return path;
    }

    public static TestAgent Start(string folder) => StartExisting(Install(folder));

    public static TestAgent StartExisting(string path)
    {
        var startInfo = new ProcessStartInfo(path)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        };
        return new TestAgent(path, Process.Start(startInfo)!);
    }

    // Waits, because the file stays locked until the process has exited.
    public void Dispose()
    {
        Process.Kill();
        Process.WaitForExit();
        Process.Dispose();
    }
}
