using System.ComponentModel;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GameOver.Windows.Infrastructure.Security;

internal static partial class TokenPrivileges
{
    public const string TakeOwnership = "SeTakeOwnershipPrivilege";
    public const string Restore = "SeRestorePrivilege";

    private const uint TokenQuery = 0x8;
    private const uint TokenAdjustPrivileges = 0x20;
    private const uint PrivilegeEnabled = 2;
    private const int ErrorNotAllAssigned = 1300;

    // Returns a scope that puts every privilege back into its previous state.
    public static IDisposable Enable(params ReadOnlySpan<string> privilegeNames)
    {
        List<IDisposable> scopes = [];
        try
        {
            foreach (var name in privilegeNames)
                scopes.Add(EnableOne(name));
        }
        catch
        {
            foreach (var scope in scopes)
                scope.Dispose();
            throw;
        }

        scopes.Reverse();
        return new CompositeScope(scopes);
    }

    private static Scope EnableOne(string privilegeName)
    {
        var token = OpenToken();
        try
        {
            var luid = LookupLuid(privilegeName);
            var previous = Adjust(token, luid, PrivilegeEnabled);

            // The previous state lists only privileges that the call changed: none means it was enabled already.
            if (previous.Count == 0)
            {
                token.Dispose();
                return new Scope(null, luid);
            }

            return new Scope(token, luid);
        }
        catch
        {
            token.Dispose();
            throw;
        }
    }

    private static SafeFileHandle OpenToken()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenQuery | TokenAdjustPrivileges, out var token))
            throw new Win32Exception(Marshal.GetLastPInvokeError());

        return token;
    }

    private static long LookupLuid(string privilegeName)
    {
        if (!LookupPrivilegeValue(null, privilegeName, out var luid))
            throw new Win32Exception(Marshal.GetLastPInvokeError());

        return luid;
    }

    private static PrivilegeState Adjust(SafeFileHandle token, long luid, uint attributes)
    {
        var state = new PrivilegeState
        {
            Count = 1,
            LuidLow = (uint)(luid & 0xFFFFFFFF),
            LuidHigh = (int)(luid >> 32),
            Attributes = attributes,
        };
        var size = (uint)Marshal.SizeOf<PrivilegeState>();
        var succeeded = AdjustTokenPrivileges(token, false, ref state, size, out var previous, out _);
        var error = Marshal.GetLastPInvokeError();
        if (!succeeded || error == ErrorNotAllAssigned)
            throw new Win32Exception(error);

        return previous;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint access, out SafeFileHandle token);

    [LibraryImport(
        "advapi32.dll",
        EntryPoint = "LookupPrivilegeValueW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LookupPrivilegeValue(string? systemName, string name, out long luid);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustTokenPrivileges(
        SafeFileHandle token,
        [MarshalAs(UnmanagedType.Bool)] bool disableAll,
        ref PrivilegeState newState,
        uint bufferLength,
        out PrivilegeState previousState,
        out uint returnLength
    );

    // TOKEN_PRIVILEGES with one LUID_AND_ATTRIBUTES entry; the LUID is split into two 4-byte fields as in the SDK.
    [StructLayout(LayoutKind.Sequential)]
    private struct PrivilegeState
    {
        public uint Count;
        public uint LuidLow;
        public int LuidHigh;
        public uint Attributes;
    }

    private sealed class CompositeScope : IDisposable
    {
        private readonly List<IDisposable> _scopes;

        public CompositeScope(List<IDisposable> scopes) => _scopes = scopes;

        public void Dispose()
        {
            ExceptionDispatchInfo? first = null;
            foreach (var scope in _scopes)
            {
                try
                {
                    scope.Dispose();
                }
                catch (Exception exception)
                {
                    first ??= ExceptionDispatchInfo.Capture(exception);
                }
            }

            first?.Throw();
        }
    }

    private sealed class Scope : IDisposable
    {
        private readonly SafeFileHandle? _token;
        private readonly long _luid;

        public Scope(SafeFileHandle? token, long luid)
        {
            _token = token;
            _luid = luid;
        }

        public void Dispose()
        {
            if (_token is null)
                return;

            try
            {
                Adjust(_token, _luid, 0);
            }
            finally
            {
                _token.Dispose();
            }
        }
    }
}
