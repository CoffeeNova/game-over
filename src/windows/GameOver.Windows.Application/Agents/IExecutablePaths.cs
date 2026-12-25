namespace GameOver.Windows.Application.Agents;

public sealed record ResolvedPath(string Value);

public sealed record PathUnresolvedError(int Win32Error);

public union ResolvePathResult(ResolvedPath, PathUnresolvedError);

public interface IExecutablePaths
{
    // The path with links resolved, as IRunningProcess.ReadPath reports it.
    ResolvePathResult Resolve(string executable);
}
