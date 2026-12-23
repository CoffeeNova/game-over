using System.Diagnostics;

namespace GameOver.Windows.IntegrationTests.Agents;

// A copy of cmd.exe that waits for input, so it runs until it is ended.
internal sealed class TestAgent : IDisposable
{
    private static readonly TimeSpan _startLimit = TimeSpan.FromSeconds(10);

    public const string FileName = "GameOver.TestAgent.exe";

    private TestAgent(string path, Process process)
    {
        Path = path;
        Process = process;
    }

    public string Path { get; }

    public Process Process { get; }

    public static Task<TestAgent> Start(string folder, CancellationToken cancellationToken)
    {
        var path = System.IO.Path.Combine(folder, FileName);
        File.Copy(System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe"), path);
        return StartExisting(path, cancellationToken);
    }

    public static async Task<TestAgent> StartExisting(string path, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(path)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        };
        var process = Process.Start(startInfo)!;

        var agent = new TestAgent(path, process);
        try
        {
            await agent.WaitForFirstOutput(cancellationToken);
            return agent;
        }
        catch
        {
            agent.Dispose();
            throw;
        }
    }

    // Waits, because the file stays locked until the process has exited.
    public void Dispose()
    {
        Process.Kill();
        Process.WaitForExit();
        Process.Dispose();
    }

    // The first output proves that the process is initialized, so its path can be read.
    // WaitAsync keeps the limit even if the pipe read ignores the cancellation.
    private async Task WaitForFirstOutput(CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_startLimit);
        var read = Process.StandardOutput.ReadAsync(new char[1], limit.Token);
        await read.AsTask().WaitAsync(limit.Token);
    }
}
