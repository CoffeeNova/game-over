using System.Runtime.InteropServices;

namespace GameOver.Windows.Infrastructure.Security;

public sealed record RedirectionGuardEnabled;

public sealed record RedirectionGuardUnavailable(int Win32Error);

public union RedirectionGuardResult(RedirectionGuardEnabled, RedirectionGuardUnavailable);

// Enforce mode of the RedirectionGuard policy: the process does not follow junctions made by non-administrators.
// The setting cannot be turned off for the life of the process.
public static partial class RedirectionGuard
{
    private const int ProcessRedirectionTrustPolicy = 16;
    private const uint EnforceRedirectionTrust = 0x1;

    public static RedirectionGuardResult Enable()
    {
        var flags = EnforceRedirectionTrust;
        if (SetProcessMitigationPolicy(ProcessRedirectionTrustPolicy, ref flags, sizeof(uint)))
            return new RedirectionGuardEnabled();

        return new RedirectionGuardUnavailable(Marshal.GetLastPInvokeError());
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessMitigationPolicy(int policy, ref uint buffer, nuint length);
}
