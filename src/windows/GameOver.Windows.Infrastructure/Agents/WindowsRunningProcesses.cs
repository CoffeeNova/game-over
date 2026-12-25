using System.Diagnostics;
using GameOver.Windows.Application.Agents;

namespace GameOver.Windows.Infrastructure.Agents;

internal sealed class WindowsRunningProcesses : IRunningProcesses
{
    public IReadOnlyList<IRunningProcess> List() =>
        [.. Process.GetProcesses().Select(process => new WindowsRunningProcess(process))];
}
