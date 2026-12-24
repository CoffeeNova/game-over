using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Application.Agents;

internal sealed record LeftoverEnded;

internal sealed record NothingToEnd;

internal sealed record LeftoverStillRunsError;

internal sealed record LeftoverRefusedError(int Win32Error);

internal union EndLeftoverResult(LeftoverEnded, NothingToEnd, LeftoverStillRunsError, LeftoverRefusedError);

internal sealed class LeftoverAgents : ILeftoverAgents
{
    private static readonly TimeSpan _exitLimit = TimeSpan.FromSeconds(5);
    private readonly IRunningProcesses _processes;
    private readonly IExecutablePaths _paths;
    private readonly AgentExecutable _executable;
    private readonly TimeProvider _time;
    private readonly ILogger<LeftoverAgents> _logger;

    public LeftoverAgents(
        IRunningProcesses processes,
        IExecutablePaths paths,
        AgentExecutable executable,
        TimeProvider time,
        ILogger<LeftoverAgents> logger
    )
    {
        _processes = processes;
        _paths = paths;
        _executable = executable;
        _time = time;
        _logger = logger;
    }

    public async Task EndAll(CancellationToken cancellationToken)
    {
        var processes = _processes.List();
        try
        {
            var installed = InstalledPath();
            var results = await Task.WhenAll(
                processes.Where(MayBeAgent).Select(process => End(process, installed, cancellationToken))
            );
            Report(results);
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    // Failing here would end the host before any agent starts, so the configured path is the fallback.
    private string InstalledPath()
    {
        var result = _paths.Resolve(_executable.Path);
        if (result is ResolvedPath resolved)
            return resolved.Value;

        if (result is PathUnresolvedError error)
            _logger.LogWarning("The agent path could not be resolved, error {Win32Error}.", error.Win32Error);

        return _executable.Path;
    }

    // A process started through the short name of the file has that name, which contains "~".
    private bool MayBeAgent(IRunningProcess process) =>
        process.Name.Equals(_executable.ProcessName, StringComparison.OrdinalIgnoreCase)
        || process.Name.Contains('~', StringComparison.Ordinal);

    private async Task<EndLeftoverResult> End(
        IRunningProcess process,
        string installed,
        CancellationToken cancellationToken
    ) =>
        process.ReadPath() switch
        {
            ProcessPath path when path.Value.Equals(installed, StringComparison.OrdinalIgnoreCase) => await Terminate(
                process,
                cancellationToken
            ),
            ProcessPath or ProcessExited => new NothingToEnd(),
            ProcessRefusedError error => await WaitAfterRefusal(process, error, cancellationToken),
            null => throw new UnreachableException(),
        };

    private async Task<EndLeftoverResult> Terminate(IRunningProcess process, CancellationToken cancellationToken) =>
        process.Terminate() switch
        {
            ProcessTerminated => await WaitAfterEnd(process, cancellationToken),
            ProcessExited => new NothingToEnd(),
            ProcessRefusedError error => await WaitAfterRefusal(process, error, cancellationToken),
            null => throw new UnreachableException(),
        };

    private async Task<EndLeftoverResult> WaitAfterEnd(IRunningProcess process, CancellationToken cancellationToken)
    {
        if (await ExitsInTime(process, cancellationToken))
            return new LeftoverEnded();

        return new LeftoverStillRunsError();
    }

    // Windows also refuses access to a process that is exiting, which is not a failure.
    private async Task<EndLeftoverResult> WaitAfterRefusal(
        IRunningProcess process,
        ProcessRefusedError error,
        CancellationToken cancellationToken
    )
    {
        if (await ExitsInTime(process, cancellationToken))
            return new NothingToEnd();

        return new LeftoverRefusedError(error.Win32Error);
    }

    private async Task<bool> ExitsInTime(IRunningProcess process, CancellationToken cancellationToken)
    {
        using var limit = new CancellationTokenSource(_exitLimit, _time);
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        try
        {
            return await process.WaitForExit(waiting.Token) is ProcessExited;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The time limit is over. The caller reports the process as not ended.
            return false;
        }
    }

    private void Report(IReadOnlyList<EndLeftoverResult> results)
    {
        var ended = results.Count(result => result is LeftoverEnded);
        if (ended > 0)
            _logger.LogInformation("Ended {Count} agents of an earlier service run.", ended);

        foreach (var result in results)
            ReportFailure(result);
    }

    private void ReportFailure(EndLeftoverResult result)
    {
        if (result is LeftoverStillRunsError)
            _logger.LogWarning("An ended agent of an earlier service run is still running.");

        if (result is LeftoverRefusedError error)
            LogRefusal(error.Win32Error);
    }

    private void LogRefusal(int error) =>
        _logger.LogWarning("An agent of an earlier service run could not be ended, error {Win32Error}.", error);
}
