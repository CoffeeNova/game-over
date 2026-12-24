using System.Runtime.InteropServices;
using GameOver.Windows.Application.Agents;
using GameOver.Windows.Infrastructure.Sessions;
using Microsoft.Win32.SafeHandles;

namespace GameOver.Windows.Infrastructure.Agents;

internal sealed partial class WindowsAgentProcesses : IAgentProcesses
{
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const string UserDesktop = @"winsta0\default";

    public StartAgentResult Start(string executable, int sessionId)
    {
        if (!WtsQueryUserToken(sessionId, out var token))
            return TokenFailure(Marshal.GetLastPInvokeError());

        using (token)
            return StartWithEnvironment(executable, token);
    }

    private static StartAgentResult TokenFailure(int error)
    {
        if (SessionTokenErrors.MeansNoUser(error))
            return new SessionWithoutUser();

        return new AgentStartFailedError(AgentStartStep.ReadUserToken, error);
    }

    private static StartAgentResult StartWithEnvironment(string executable, SafeAccessTokenHandle token)
    {
        if (!CreateEnvironmentBlock(out var environment, token, inherit: false))
            return new AgentStartFailedError(AgentStartStep.CreateEnvironment, Marshal.GetLastPInvokeError());

        try
        {
            return CreateAgent(executable, token, environment);
        }
        finally
        {
            // The result does not matter: a failure leaks the block, and the outcome of the start is already known.
            _ = DestroyEnvironmentBlock(environment);
        }
    }

    private static StartAgentResult CreateAgent(string executable, SafeAccessTokenHandle token, nint environment)
    {
        var desktop = Marshal.StringToCoTaskMemUni(UserDesktop);
        try
        {
            var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = desktop };
            if (!CreateProcess(executable, token, environment, in startup, out var process))
                return new AgentStartFailedError(AgentStartStep.CreateProcess, Marshal.GetLastPInvokeError());

            using var thread = new SafeWaitHandle(process.Thread, ownsHandle: true);
            return new AgentStarted(new WindowsAgentProcess(new SafeProcessHandle(process.Process, ownsHandle: true)));
        }
        finally
        {
            Marshal.FreeCoTaskMem(desktop);
        }
    }

    private static bool CreateProcess(
        string executable,
        SafeAccessTokenHandle token,
        nint environment,
        in StartupInfo startup,
        out ProcessInformation process
    ) =>
        CreateProcessAsUser(
            token,
            executable,
            commandLine: 0,
            processAttributes: 0,
            threadAttributes: 0,
            inheritHandles: false,
            CreateUnicodeEnvironment,
            environment,
            Path.GetDirectoryName(executable),
            in startup,
            out process
        );

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQueryUserToken", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WtsQueryUserToken(int sessionId, out SafeAccessTokenHandle token);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateEnvironmentBlock(
        out nint environment,
        SafeAccessTokenHandle token,
        [MarshalAs(UnmanagedType.Bool)] bool inherit
    );

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyEnvironmentBlock(nint environment);

    [LibraryImport(
        "advapi32.dll",
        EntryPoint = "CreateProcessAsUserW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcessAsUser(
        SafeAccessTokenHandle token,
        string applicationName,
        nint commandLine,
        nint processAttributes,
        nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint creationFlags,
        nint environment,
        string? currentDirectory,
        in StartupInfo startupInfo,
        out ProcessInformation processInformation
    );

    // STARTUPINFOW
    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public nint Reserved;
        public nint Desktop;
        public nint Title;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int WidthInCharacters;
        public int HeightInCharacters;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2Size;
        public nint Reserved2;
        public nint StandardInput;
        public nint StandardOutput;
        public nint StandardError;
    }

    // PROCESS_INFORMATION
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct ProcessInformation
    {
        public readonly nint Process;
        public readonly nint Thread;
        public readonly int ProcessId;
        public readonly int ThreadId;
    }
}
