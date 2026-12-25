using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using GameOver.Windows.Application.Agents;
using Microsoft.Win32.SafeHandles;

namespace GameOver.Windows.Infrastructure.Agents;

// Process reports a process that has exited with an InvalidOperationException.
internal sealed partial class WindowsRunningProcess : IRunningProcess
{
    private readonly Process _process;

    public WindowsRunningProcess(Process process)
    {
        _process = process;
    }

    public string Name => _process.ProcessName;

    // Process.MainModule would keep a junction in the path. QueryFullProcessImageName resolves it, but may still
    // report short names, which GetFullPath expands. Process keeps the handle open, so the ID is not reused.
    public ReadProcessPathResult ReadPath()
    {
        try
        {
            var path = new char[short.MaxValue];
            var length = path.Length;
            if (!QueryFullProcessImageName(_process.SafeHandle, flags: 0, path, ref length))
                return new ProcessRefusedError(Marshal.GetLastPInvokeError());

            return new ProcessPath(Path.GetFullPath(new string(path, 0, length)));
        }
        catch (InvalidOperationException)
        {
            return new ProcessExited();
        }
        catch (Win32Exception exception)
        {
            return new ProcessRefusedError(exception.NativeErrorCode);
        }
    }

    public TerminateProcessResult Terminate()
    {
        try
        {
            _process.Kill();
            return new ProcessTerminated();
        }
        catch (InvalidOperationException)
        {
            return new ProcessExited();
        }
        catch (Win32Exception exception)
        {
            return new ProcessRefusedError(exception.NativeErrorCode);
        }
    }

    public async Task<WaitForProcessResult> WaitForExit(CancellationToken cancellationToken)
    {
        try
        {
            await _process.WaitForExitAsync(cancellationToken);
            return new ProcessExited();
        }
        catch (InvalidOperationException)
        {
            return new ProcessExited();
        }
        catch (Win32Exception exception)
        {
            return new ProcessRefusedError(exception.NativeErrorCode);
        }
    }

    public void Dispose() => _process.Dispose();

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
}
