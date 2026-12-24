namespace GameOver.Windows.Application.Agents;

public sealed record ProcessPath(string Value);

public sealed record ProcessTerminated;

public sealed record ProcessExited;

public sealed record ProcessRefusedError(int Win32Error);

public union ReadProcessPathResult(ProcessPath, ProcessExited, ProcessRefusedError);

public union TerminateProcessResult(ProcessTerminated, ProcessExited, ProcessRefusedError);

public union WaitForProcessResult(ProcessExited, ProcessRefusedError);

public interface IRunningProcess : IDisposable
{
    string Name { get; }

    // After a path was read, the object stays bound to that process, even when Windows reuses the process ID.
    ReadProcessPathResult ReadPath();

    TerminateProcessResult Terminate();

    Task<WaitForProcessResult> WaitForExit(CancellationToken cancellationToken);
}
