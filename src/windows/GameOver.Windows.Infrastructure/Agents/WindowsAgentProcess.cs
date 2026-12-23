using System.ComponentModel;
using GameOver.Windows.Application.Agents;
using Microsoft.Win32.SafeHandles;

namespace GameOver.Windows.Infrastructure.Agents;

internal sealed class WindowsAgentProcess : IAgentProcess
{
    private readonly SafeProcessHandle _process;

    private const int AccessDenied = 5;

    // Takes over the handle from the creation of the process: opening the process again by its ID may be refused.
    public WindowsAgentProcess(SafeProcessHandle process)
    {
        _process = process;
    }

    public Task WaitForExit(CancellationToken cancellationToken) => _process.WaitForExitAsync(cancellationToken);

    // The handle has full access, so a denied access means that the process is already exiting, for example at sign-out.
    // Kill ignores that only once the process has an exit code.
    public void Terminate()
    {
        try
        {
            _process.Kill();
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == AccessDenied)
        {
            // Nothing is lost: the caller waits for the exit and reports a process that stays.
        }
    }

    public void Dispose() => _process.Dispose();
}
