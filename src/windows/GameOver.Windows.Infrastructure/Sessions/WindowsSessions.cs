using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using GameOver.Windows.Application.Sessions;
using Microsoft.Win32.SafeHandles;

namespace GameOver.Windows.Infrastructure.Sessions;

internal sealed partial class WindowsSessions : IWindowsSessions
{
    private const int FileNotFound = 2;
    private const int AccessDenied = 5;
    private const int InvalidHandle = 6;
    private const int NoToken = 1008;
    private const int PrivilegeNotHeld = 1314;
    private const int NoneMapped = 1332;
    private const int SessionNotFound = 7022;

    // WTS_INFO_CLASS values.
    private const int UserNameClass = 5;
    private const int DomainNameClass = 7;
    private const int SessionInfoExClass = 25;

    // WTSGetActiveConsoleSessionId returns 0xFFFFFFFF when no session is attached.
    private const int NoConsoleSession = -1;

    public ReadSessionIdsResult ReadSessionIds()
    {
        if (!WtsEnumerateSessions(0, 0, 1, out var sessions, out var count))
            return new SessionsUnavailableError(Marshal.GetLastPInvokeError());

        try
        {
            return ToSessionIds(sessions, count);
        }
        finally
        {
            WtsFreeMemory(sessions);
        }
    }

    public int? ReadActiveConsoleId()
    {
        var sessionId = WtsGetActiveConsoleSessionId();
        return sessionId == NoConsoleSession ? null : sessionId;
    }

    // The token gives the SID without depending on a name. It needs LocalSystem, which --console does not have.
    public ReadUserResult ReadUser(int sessionId)
    {
        if (!WtsQueryUserToken(sessionId, out var token))
        {
            var error = Marshal.GetLastPInvokeError();
            return error == PrivilegeNotHeld ? ReadUserByAccountName(sessionId) : Failure(error);
        }

        using (token)
            return ReadTokenUser(token);
    }

    public SessionLockState ReadLockState(int sessionId)
    {
        if (!WtsQuerySessionInformation(0, sessionId, SessionInfoExClass, out var buffer, out _))
            return SessionLockState.Unknown;

        try
        {
            return LockStateOf(buffer);
        }
        finally
        {
            WtsFreeMemory(buffer);
        }
    }

    private static SessionIds ToSessionIds(nint sessions, int count)
    {
        var size = Marshal.SizeOf<SessionInfo>();
        return new SessionIds([
            .. Enumerable
                .Range(0, count)
                .Select(index => Marshal.PtrToStructure<SessionInfo>(sessions + index * size).SessionId),
        ]);
    }

    // An exception here would end the process when it comes from a session notification.
    private static ReadUserResult ReadTokenUser(SafeAccessTokenHandle token)
    {
        try
        {
            using var identity = new WindowsIdentity(token.DangerousGetHandle());
            return new SignedInUser(identity.User!.Value);
        }
        catch (ArgumentException)
        {
            return new UserUnreadableError(InvalidHandle);
        }
        catch (SecurityException)
        {
            return new UserUnreadableError(AccessDenied);
        }
    }

    private static ReadUserResult ReadUserByAccountName(int sessionId)
    {
        if (!TryReadText(sessionId, UserNameClass, out var name))
            return Failure(Marshal.GetLastPInvokeError());

        if (name.Length == 0)
            return new NoUser();

        if (!TryReadText(sessionId, DomainNameClass, out var domain))
            return Failure(Marshal.GetLastPInvokeError());

        return Translate(new NTAccount(domain, name));
    }

    private static ReadUserResult Translate(NTAccount account)
    {
        try
        {
            return new SignedInUser(account.Translate(typeof(SecurityIdentifier)).Value);
        }
        catch (IdentityNotMappedException)
        {
            return new UserUnreadableError(NoneMapped);
        }
        catch (Win32Exception exception)
        {
            return new UserUnreadableError(exception.NativeErrorCode);
        }
        catch (UnauthorizedAccessException)
        {
            return new UserUnreadableError(AccessDenied);
        }
    }

    private static ReadUserResult Failure(int error) =>
        error switch
        {
            NoToken => new NoUser(),
            FileNotFound or SessionNotFound => new SessionGone(),
            _ => new UserUnreadableError(error),
        };

    private static bool TryReadText(int sessionId, int infoClass, out string text)
    {
        text = string.Empty;
        if (!WtsQuerySessionInformation(0, sessionId, infoClass, out var buffer, out _))
            return false;

        text = Marshal.PtrToStringUni(buffer)!;
        WtsFreeMemory(buffer);
        return true;
    }

    // WTSINFOEX: Level at offset 0, WTSINFOEX_LEVEL1.SessionFlags at offset 16.
    private static SessionLockState LockStateOf(nint info)
    {
        if (Marshal.ReadInt32(info) != 1)
            return SessionLockState.Unknown;

        return Marshal.ReadInt32(info, 16) switch
        {
            0 => SessionLockState.Locked,
            1 => SessionLockState.Unlocked,
            _ => SessionLockState.Unknown,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct SessionInfo
    {
        public readonly int SessionId;
        public readonly nint WinStationName;
        public readonly int State;
    }

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSEnumerateSessionsW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WtsEnumerateSessions(
        nint server,
        uint reserved,
        uint version,
        out nint sessions,
        out int count
    );

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WtsQuerySessionInformation(
        nint server,
        int sessionId,
        int infoClass,
        out nint buffer,
        out uint bytes
    );

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQueryUserToken", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WtsQueryUserToken(int sessionId, out SafeAccessTokenHandle token);

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSFreeMemory")]
    private static partial void WtsFreeMemory(nint memory);

    [LibraryImport("kernel32.dll", EntryPoint = "WTSGetActiveConsoleSessionId")]
    private static partial int WtsGetActiveConsoleSessionId();
}
