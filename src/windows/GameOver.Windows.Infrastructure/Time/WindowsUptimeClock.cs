using System.Runtime.InteropServices;
using GameOver.Windows.Application.Time;

namespace GameOver.Windows.Infrastructure.Time;

internal sealed partial class WindowsUptimeClock : IUptimeClock
{
    // Not Environment.TickCount64: its behavior during sleep is not documented for this runtime.
    public TimeSpan Elapsed => TimeSpan.FromMilliseconds((long)GetTickCount64());

    [LibraryImport("kernel32.dll")]
    private static partial ulong GetTickCount64();
}
