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

    public static TestAgent Start(string folder)
    {
        var path = System.IO.Path.Combine(folder, FileName);
        File.Copy(System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe"), path);
        return StartExisting(path);
    }

    public static TestAgent StartExisting(string path)
    {
        var startInfo = new ProcessStartInfo(path)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        };
        var process = Process.Start(startInfo)!;

        // The first output proves that the process is initialized, so its path can be read.
        process.StandardOutput.Read();
        return new TestAgent(path, process);
    }

    // Waits, because the file stays locked until the process has exited.
    public void Dispose()
    {
        Process.Kill();
        Process.WaitForExit();
        Process.Dispose();
    }
}
