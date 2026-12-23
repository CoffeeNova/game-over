using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using GameOver.Windows.Application.Agents;
using GameOver.Windows.Infrastructure.Sessions;
using Microsoft.Win32.SafeHandles;

namespace GameOver.Windows.Infrastructure.Agents;

internal sealed partial class WindowsAgentProcesses : IAgentProcesses
{
    private static readonly TimeSpan _exitLimit = TimeSpan.FromSeconds(5);

    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const string UserDesktop = @"winsta0\default";
    private const string LongPathPrefix = @"\\?\";

    public StartAgentResult Start(string executable, int sessionId)
    {
        if (!WtsQueryUserToken(sessionId, out var token))
            return TokenFailure(Marshal.GetLastPInvokeError());

        using (token)
            return StartWithEnvironment(executable, token);
    }

    public async Task<EndedAgents> EndAll(string executable, CancellationToken cancellationToken)
    {
        var processes = Process.GetProcesses();
        try
        {
            var name = Path.GetFileNameWithoutExtension(executable);
            var installed = FinalPathOf(executable);
            var outcomes = await Task.WhenAll(
                processes
                    .Where(process => MayRun(process, name))
                    .Select(process => EndLeftover(process, installed, cancellationToken))
            );
            return ToEndedAgents(outcomes);
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    // Windows reports the path of a process with junctions resolved, so the installed path needs the same.
    // A path that Windows cannot resolve stays as it is.
    private static string FinalPathOf(string executable)
    {
        var fullPath = Path.GetFullPath(executable);
        if (!File.Exists(fullPath))
            return fullPath;

        try
        {
            return ResolveLinks(fullPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The file cannot be opened, for example while another process locks it.
            // Failing here would end the host before any agent starts.
            return fullPath;
        }
    }

    private static string ResolveLinks(string fullPath)
    {
        using var file = File.OpenHandle(fullPath, share: FileShare.ReadWrite | FileShare.Delete);
        var path = new char[short.MaxValue];
        var length = GetFinalPathNameByHandle(file, path, path.Length, flags: 0);
        if (length == 0 || length >= path.Length)
            return fullPath;

        var finalPath = new string(path, 0, length);
        return finalPath.StartsWith(LongPathPrefix, StringComparison.Ordinal)
            ? finalPath[LongPathPrefix.Length..]
            : finalPath;
    }

    // A process started through the short name of the file has that name, which contains "~".
    private static bool MayRun(Process process, string name) =>
        process.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase)
        || process.ProcessName.Contains('~', StringComparison.Ordinal);

    private static EndedAgents ToEndedAgents(IReadOnlyList<LeftoverOutcome?> outcomes) =>
        new(
            outcomes.Count(outcome => outcome is { Ended: true }),
            [
                .. outcomes
                    .OfType<LeftoverOutcome>()
                    .Where(outcome => !outcome.Ended)
                    .Select(outcome => outcome.Win32Error),
            ]
        );

    private static StartAgentResult TokenFailure(int error)
    {
        if (SessionTokenErrors.MeansNoUser(error))
            return new SessionWithoutUser();

        return new AgentStartFailedError(AgentStartStep.ReadUserToken, error);
    }

    private static StartAgentResult StartWithEnvironment(string executable, SafeAccessTokenHandle token)
    {
        if (!CreateEnvironmentBlock(out var environment, token, inherit: false))
            return new AgentStartFailedError(AgentStartStep.CreateEnvironment, Marshal.GetLastPInvokeError());

        try
        {
            return CreateAgent(executable, token, environment);
        }
        finally
        {
            // The result does not matter: a failure leaks the block, and the outcome of the start is already known.
            _ = DestroyEnvironmentBlock(environment);
        }
    }

    private static StartAgentResult CreateAgent(string executable, SafeAccessTokenHandle token, nint environment)
    {
        var desktop = Marshal.StringToCoTaskMemUni(UserDesktop);
        try
        {
            var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = desktop };
            if (!CreateProcess(executable, token, environment, in startup, out var process))
                return new AgentStartFailedError(AgentStartStep.CreateProcess, Marshal.GetLastPInvokeError());

            using var thread = new SafeWaitHandle(process.Thread, ownsHandle: true);
            return new AgentStarted(new WindowsAgentProcess(new SafeProcessHandle(process.Process, ownsHandle: true)));
        }
        finally
        {
            Marshal.FreeCoTaskMem(desktop);
        }
    }

    private static bool CreateProcess(
        string executable,
        SafeAccessTokenHandle token,
        nint environment,
        in StartupInfo startup,
        out ProcessInformation process
    ) =>
        CreateProcessAsUser(
            token,
            executable,
            commandLine: 0,
            processAttributes: 0,
            threadAttributes: 0,
            inheritHandles: false,
            CreateUnicodeEnvironment,
            environment,
            Path.GetDirectoryName(executable),
            in startup,
            out process
        );

    private static async Task<LeftoverOutcome?> EndLeftover(
        Process process,
        string installed,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await EndIfInstalled(process, installed, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // The process has exited, so there is nothing to end.
            return null;
        }
        catch (Win32Exception exception)
        {
            return await OutcomeOfRefusal(process, exception.NativeErrorCode, cancellationToken);
        }
    }

    private static async Task<LeftoverOutcome?> EndIfInstalled(
        Process process,
        string installed,
        CancellationToken cancellationToken
    )
    {
        // The open handle keeps the ID from being reused between the path check and the kill.
        _ = process.SafeHandle;
        var path = new char[short.MaxValue];
        var length = path.Length;
        if (!QueryFullProcessImageName(process.SafeHandle, flags: 0, path, ref length))
            return await OutcomeOfRefusal(process, Marshal.GetLastPInvokeError(), cancellationToken);

        if (!IsSameFile(new string(path, 0, length), installed))
            return null;

        process.Kill();
        var exited = await ExitsInTime(process, cancellationToken);
        return new LeftoverOutcome(Ended: exited, Win32Error: null);
    }

    // Process.MainModule would keep a junction in the path. QueryFullProcessImageName resolves it, but may still
    // report short names, which GetFullPath expands.
    private static bool IsSameFile(string path, string installed) =>
        string.Equals(Path.GetFullPath(path), installed, StringComparison.OrdinalIgnoreCase);

    // Windows also refuses access to a process that is exiting, which is not a failure.
    private static async Task<LeftoverOutcome?> OutcomeOfRefusal(
        Process process,
        int error,
        CancellationToken cancellationToken
    )
    {
        var failed = new LeftoverOutcome(Ended: false, Win32Error: error);
        try
        {
            return await ExitsInTime(process, cancellationToken) ? null : failed;
        }
        catch (InvalidOperationException)
        {
            // The process has exited, so there is nothing to end.
            return null;
        }
        catch (Win32Exception)
        {
            // The caller logs the error of the first refusal.
            return failed;
        }
    }

    private static async Task<bool> ExitsInTime(Process process, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_exitLimit);
        try
        {
            await process.WaitForExitAsync(limit.Token);
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The time limit is over. The caller counts the process as not ended.
            return false;
        }
    }

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQueryUserToken", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WtsQueryUserToken(int sessionId, out SafeAccessTokenHandle token);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateEnvironmentBlock(
        out nint environment,
        SafeAccessTokenHandle token,
        [MarshalAs(UnmanagedType.Bool)] bool inherit
    );

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyEnvironmentBlock(nint environment);

    [LibraryImport(
        "advapi32.dll",
        EntryPoint = "CreateProcessAsUserW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcessAsUser(
        SafeAccessTokenHandle token,
        string applicationName,
        nint commandLine,
        nint processAttributes,
        nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint creationFlags,
        nint environment,
        string? currentDirectory,
        in StartupInfo startupInfo,
        out ProcessInformation processInformation
    );

    [LibraryImport(
        "kernel32.dll",
        EntryPoint = "QueryFullProcessImageNameW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(
        SafeProcessHandle process,
        uint flags,
        [Out] char[] name,
        ref int size
    );

    [LibraryImport(
        "kernel32.dll",
        EntryPoint = "GetFinalPathNameByHandleW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    private static partial int GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, int size, uint flags);

    // No outcome for a process that needs no ending; the error is null when the process did not exit in time.
    private sealed record LeftoverOutcome(bool Ended, int? Win32Error);

    // STARTUPINFOW
    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public nint Reserved;
        public nint Desktop;
        public nint Title;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int WidthInCharacters;
        public int HeightInCharacters;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2Size;
        public nint Reserved2;
        public nint StandardInput;
        public nint StandardOutput;
        public nint StandardError;
    }

    // PROCESS_INFORMATION
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct ProcessInformation
    {
        public readonly nint Process;
        public readonly nint Thread;
        public readonly int ProcessId;
        public readonly int ThreadId;
    }
}
