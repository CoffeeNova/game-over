using System.ComponentModel;
using System.Runtime.InteropServices;
using GameOver.Windows.Application.Agents;
using Microsoft.Win32.SafeHandles;

namespace GameOver.Windows.Infrastructure.Agents;

internal sealed partial class WindowsAgentProcess : IAgentProcess
{
    private readonly ProcessWaitHandle _process;

    private const int AccessDenied = 5;

    // Takes over the handle from the creation of the process: opening the process again by its ID may be refused.
    public WindowsAgentProcess(SafeWaitHandle process)
    {
        _process = new ProcessWaitHandle(process);
    }

    public async Task WaitForExit(CancellationToken cancellationToken)
    {
        var exit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = ThreadPool.RegisterWaitForSingleObject(
            _process,
            (_, _) => exit.TrySetResult(),
            null,
            Timeout.InfiniteTimeSpan,
            executeOnlyOnce: true
        );
        try
        {
            await exit.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            registration.Unregister(null);
        }
    }

    // The handle has full access, so a denied access means that the process is already exiting, for example at sign-out.
    public void Terminate()
    {
        if (TerminateProcess(_process.SafeWaitHandle, 1))
            return;

        var error = Marshal.GetLastPInvokeError();
        if (error != AccessDenied)
            throw new Win32Exception(error);
    }

    public void Dispose() => _process.Dispose();

    private sealed class ProcessWaitHandle : WaitHandle
    {
        public ProcessWaitHandle(SafeWaitHandle process)
        {
            SafeWaitHandle = process;
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateProcess(SafeWaitHandle process, uint exitCode);
}
