using System.ComponentModel;
using System.Diagnostics;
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

    public ReadSessionsResult Read()
    {
        if (!WtsEnumerateSessions(0, 0, 1, out var sessions, out var count))
            return new SessionsUnavailableError(Marshal.GetLastPInvokeError());

        try
        {
            return ReadEach(SessionIds(sessions, count));
        }
        finally
        {
            WtsFreeMemory(sessions);
        }
    }

    private static List<uint> SessionIds(nint sessions, int count)
    {
        var size = Marshal.SizeOf<SessionInfo>();
        return
        [
            .. Enumerable
                .Range(0, count)
                .Select(index => Marshal.PtrToStructure<SessionInfo>(sessions + index * size).SessionId),
        ];
    }

    private static SessionReadings ReadEach(List<uint> sessionIds)
    {
        var console = WtsGetActiveConsoleSessionId();
        List<SessionReading> readings = [];
        List<UnreadSession> unread = [];
        foreach (var sessionId in sessionIds)
        {
            var isConsole = sessionId == console;
            var user = ReadUser(sessionId);
            Action add = user switch
            {
                SignedInUser signedIn => () => readings.Add(SignedIn(sessionId, signedIn.Sid, isConsole)),
                NoUser => () => readings.Add(SignedOut(sessionId, isConsole)),
                SessionGone => () => { },
                UnreadableUser failed => () => unread.Add(Unread(sessionId, isConsole, failed.Win32Error)),
                null => throw new UnreachableException(),
            };
            add();
        }

        return new SessionReadings(readings, unread);
    }

    private static SessionReading SignedIn(uint sessionId, string sid, bool isActiveConsole) =>
        new((int)sessionId, sid, isActiveConsole, ReadLockState(sessionId));

    private static SessionReading SignedOut(uint sessionId, bool isActiveConsole) =>
        new((int)sessionId, null, isActiveConsole, SessionLockState.Unknown);

    private static UnreadSession Unread(uint sessionId, bool isActiveConsole, int error) =>
        new((int)sessionId, isActiveConsole, ReadLockState(sessionId), error);

    // The token gives the SID without depending on a name. It needs LocalSystem, which --console does not have.
    private static UserResult ReadUser(uint sessionId)
    {
        if (!WtsQueryUserToken(sessionId, out var token))
        {
            var error = Marshal.GetLastPInvokeError();
            return error == PrivilegeNotHeld ? ReadUserByAccountName(sessionId) : Failure(error);
        }

        using (token)
            return ReadTokenUser(token);
    }

    // An exception here would end the process when it comes from a session notification.
    private static UserResult ReadTokenUser(SafeAccessTokenHandle token)
    {
        try
        {
            using var identity = new WindowsIdentity(token.DangerousGetHandle());
            return new SignedInUser(identity.User!.Value);
        }
        catch (ArgumentException)
        {
            return new UnreadableUser(InvalidHandle);
        }
        catch (SecurityException)
        {
            return new UnreadableUser(AccessDenied);
        }
    }

    private static UserResult ReadUserByAccountName(uint sessionId)
    {
        if (!TryReadText(sessionId, UserNameClass, out var name))
            return Failure(Marshal.GetLastPInvokeError());

        if (name.Length == 0)
            return new NoUser();

        if (!TryReadText(sessionId, DomainNameClass, out var domain))
            return Failure(Marshal.GetLastPInvokeError());

        return Translate(new NTAccount(domain, name));
    }

    private static UserResult Translate(NTAccount account)
    {
        try
        {
            return new SignedInUser(account.Translate(typeof(SecurityIdentifier)).Value);
        }
        catch (IdentityNotMappedException)
        {
            return new UnreadableUser(NoneMapped);
        }
        catch (Win32Exception exception)
        {
            return new UnreadableUser(exception.NativeErrorCode);
        }
        catch (UnauthorizedAccessException)
        {
            return new UnreadableUser(AccessDenied);
        }
    }

    private static UserResult Failure(int error) =>
        error switch
        {
            NoToken => new NoUser(),
            FileNotFound or SessionNotFound => new SessionGone(),
            _ => new UnreadableUser(error),
        };

    private static bool TryReadText(uint sessionId, int infoClass, out string text)
    {
        text = string.Empty;
        if (!WtsQuerySessionInformation(0, sessionId, infoClass, out var buffer, out _))
            return false;

        text = Marshal.PtrToStringUni(buffer)!;
        WtsFreeMemory(buffer);
        return true;
    }

    private static SessionLockState ReadLockState(uint sessionId)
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
        public readonly uint SessionId;
        public readonly nint WinStationName;
        public readonly int State;
    }

    private sealed record SignedInUser(string Sid);

    private sealed record NoUser;

    private sealed record SessionGone;

    private sealed record UnreadableUser(int Win32Error);

    private union UserResult(SignedInUser, NoUser, SessionGone, UnreadableUser);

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
        uint sessionId,
        int infoClass,
        out nint buffer,
        out uint bytes
    );

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQueryUserToken", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WtsQueryUserToken(uint sessionId, out SafeAccessTokenHandle token);

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSFreeMemory")]
    private static partial void WtsFreeMemory(nint memory);

    [LibraryImport("kernel32.dll", EntryPoint = "WTSGetActiveConsoleSessionId")]
    private static partial uint WtsGetActiveConsoleSessionId();
}
