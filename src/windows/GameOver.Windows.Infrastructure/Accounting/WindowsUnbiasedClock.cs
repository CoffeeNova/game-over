using System.ComponentModel;
using System.Runtime.InteropServices;
using GameOver.Windows.Application.Accounting;

namespace GameOver.Windows.Infrastructure.Accounting;

internal sealed partial class WindowsUnbiasedClock : IUnbiasedClock
{
    public TimeSpan Elapsed =>
        QueryUnbiasedInterruptTime(out var ticks) ? TimeSpan.FromTicks((long)ticks) : throw new Win32Exception();

    // The value is in units of 100 ns, the same as a TimeSpan tick.
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryUnbiasedInterruptTime(out ulong unbiasedTime);
}
