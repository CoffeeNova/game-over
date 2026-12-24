// Installs the Windows service and agent from the working tree as a Windows service, and removes them. Development only.
// Usage and steps: docs/operations/local-development.md#run-the-windows-service
#:property TargetFramework=net11.0-windows
#:project ../../src/windows/GameOver.Windows.Infrastructure/GameOver.Windows.Infrastructure.csproj
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using GameOver.Windows.Application.Bootstrap;
using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Bootstrap;
using Microsoft.Win32.SafeHandles;

return await Script.Run(args, CancellationToken.None);

internal enum DataHandling
{
    Keep,
    Purge,
}

internal enum ServiceState
{
    NotInstalled,
    Stopped,
    Running,
    Other,
}

internal sealed record CommandResult(int ExitCode, string Output);

internal sealed class ScriptFailure(string message) : Exception(message);

internal static class Script
{
    private const string ElevationMessage = "Run from an elevated terminal (Run as administrator).";
    private const string UsageMessage = """
        Usage:
          dotnet run ../deploy/windows/dev-install.cs -- install
          dotnet run ../deploy/windows/dev-install.cs -- uninstall [--purge]
        """;

    public static async Task<int> Run(string[] args, CancellationToken cancellationToken)
    {
        Func<CancellationToken, Task<int>>? command = args switch
        {
            ["install"] => Installer.Install,
            ["uninstall"] => token => Uninstaller.Uninstall(DataHandling.Keep, token),
            ["uninstall", "--purge"] => token => Uninstaller.Uninstall(DataHandling.Purge, token),
            _ => null,
        };
        if (command is null)
        {
            Console.Error.WriteLine(UsageMessage);
            return 2;
        }

        if (!Elevation.IsElevated())
            return NotElevated();

        return await Execute(command, cancellationToken);
    }

    private static async Task<int> Execute(
        Func<CancellationToken, Task<int>> command,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await command(cancellationToken);
        }
        catch (ScriptFailure failure)
        {
            Console.Error.WriteLine(failure.Message);
            return 1;
        }
    }

    private static int NotElevated()
    {
        Console.Error.WriteLine(ElevationMessage);
        return 1;
    }
}

internal static class Elevation
{
    public static bool IsElevated() =>
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
}

internal static class Installation
{
    // Must equal ServiceName in GameOver.Windows.Service/Bootstrap/WindowsServiceBootstrap.cs.
    public const string ServiceName = "GameOver";
    public const string DisplayName = "Game Over";
    public const string Description = "Game Over screen time service (development install).";

    // The hosting package names the Event Log source after the host's ApplicationName, the assembly name.
    public const string EventLogSource = "GameOver.Windows.Service";

    public static string Root =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GameOver");
    public static string ServiceFolder => Path.Combine(Root, "service");
    public static string AgentFolder => Path.Combine(Root, "agent");
    public static string ServiceExecutable => Path.Combine(ServiceFolder, "GameOver.Windows.Service.exe");

    // Must equal DataRoot in GameOver.Windows.Service/Hosting/ServiceHostPaths.cs.
    public static string DataRoot => Path.Combine(Root, "data");
    public static string SourceRoot => Path.GetFullPath(Path.Combine(ScriptDirectory, "..", "..", "src"));

    private static string ScriptDirectory =>
        AppContext.GetData("EntryPointFileDirectoryPath") as string
        ?? throw new InvalidOperationException("Run the script with dotnet run <file>.cs.");
}

internal static class Commands
{
    public static async Task<CommandResult> Run(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken
    )
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = Installation.SourceRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo) ?? throw new ScriptFailure($"Cannot start {fileName}.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return new CommandResult(process.ExitCode, await output + await error);
    }

    public static async Task RunChecked(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken
    )
    {
        var result = await Run(fileName, arguments, cancellationToken);
        if (result.ExitCode != 0)
            throw new ScriptFailure(Failed(fileName, arguments, result));
    }

    private static string Failed(string fileName, IReadOnlyList<string> arguments, CommandResult result) =>
        $"Command failed with exit code {result.ExitCode}: {fileName} {string.Join(' ', arguments)}{Environment.NewLine}{result.Output}";
}

internal static class ServiceControl
{
    private const string Sc = "sc.exe";
    private const int NotInstalledExitCode = 1060;
    private const int StoppedCode = 1;
    private const int RunningCode = 4;
    private const uint Synchronize = 0x00100000;
    private const int ErrorInvalidParameter = 87;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    public static async Task<ServiceState> Query(CancellationToken cancellationToken)
    {
        var result = await Commands.Run(Sc, ["query", Installation.ServiceName], cancellationToken);
        return result.ExitCode == NotInstalledExitCode ? ServiceState.NotInstalled : ParseState(result.Output);
    }

    // Between two recovery restarts the service is Stopped. Disabled, Windows cannot start it while its files change.
    public static async Task Disable(CancellationToken cancellationToken)
    {
        if (await Query(cancellationToken) == ServiceState.NotInstalled)
            return;

        await Commands.RunChecked(Sc, ["config", Installation.ServiceName, "start=", "disabled"], cancellationToken);
    }

    public static async Task StopIfRunning(CancellationToken cancellationToken)
    {
        if (await Query(cancellationToken) is ServiceState.NotInstalled or ServiceState.Stopped)
            return;

        // Open the process before the stop: the open handle keeps its ID from being reused by another process.
        using var process = await OpenServiceProcess(cancellationToken);

        // A service that is already stopping answers with an error code, and the wait below covers it.
        await Commands.Run(Sc, ["stop", Installation.ServiceName], cancellationToken);
        await WaitFor(ServiceState.Stopped, cancellationToken);
        await WaitForProcessExit(process, cancellationToken);
    }

    // Returns null when the service has no process (PID 0) or the process is already gone.
    private static async Task<WaitHandle?> OpenServiceProcess(CancellationToken cancellationToken)
    {
        var result = await Commands.Run(Sc, ["queryex", Installation.ServiceName], cancellationToken);
        if (!int.TryParse(ReadValue(result.Output, "PID"), out var processId))
            throw new ScriptFailure(
                $"Cannot read the service process ID from sc.exe output:{Environment.NewLine}{result.Output}"
            );

        if (processId == 0)
            return null;

        // Process.Handle would request PROCESS_ALL_ACCESS, which an administrator is denied on a LocalSystem process.
        var handle = OpenProcess(Synchronize, false, processId);
        if (handle == IntPtr.Zero)
        {
            var error = Marshal.GetLastWin32Error();
            return error == ErrorInvalidParameter ? null : throw new Win32Exception(error);
        }

        return new ManualResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(handle, true) };
    }

    // The service reports Stopped before its process exits, and the files stay locked until then.
    private static async Task WaitForProcessExit(WaitHandle? process, CancellationToken cancellationToken)
    {
        if (process is null)
            return;

        if (!await Task.Run(() => process.WaitOne(Timeout)).WaitAsync(cancellationToken))
            throw new ScriptFailure(
                $"Process of service {Installation.ServiceName} did not exit within {Timeout.TotalSeconds} seconds."
            );
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

    public static Task WaitFor(ServiceState expected, CancellationToken cancellationToken) =>
        PollUntil(
            async token => await Query(token) == expected,
            $"Service {Installation.ServiceName} did not reach {expected} within {Timeout.TotalSeconds} seconds.",
            cancellationToken
        );

    private static async Task PollUntil(
        Func<CancellationToken, Task<bool>> isDone,
        string timeoutMessage,
        CancellationToken cancellationToken
    )
    {
        var deadline = Stopwatch.StartNew();
        while (!await isDone(cancellationToken))
        {
            if (deadline.Elapsed > Timeout)
                throw new ScriptFailure(timeoutMessage);

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    public static Task Delete(CancellationToken cancellationToken) =>
        Commands.RunChecked(Sc, ["delete", Installation.ServiceName], cancellationToken);

    public static Task Start(CancellationToken cancellationToken) =>
        Commands.RunChecked(Sc, ["start", Installation.ServiceName], cancellationToken);

    public static async Task Register(CancellationToken cancellationToken)
    {
        var verb = await Query(cancellationToken) == ServiceState.NotInstalled ? "create" : "config";
        await Commands.RunChecked(Sc, [verb, Installation.ServiceName, .. RegistrationOptions], cancellationToken);
        await Commands.RunChecked(
            Sc,
            ["description", Installation.ServiceName, Installation.Description],
            cancellationToken
        );
    }

    // failureflag 1 also applies the actions when the service stops itself with a non-zero exit code.
    public static async Task ConfigureRecovery(CancellationToken cancellationToken)
    {
        await Commands.RunChecked(
            Sc,
            [
                "failure",
                Installation.ServiceName,
                "reset=",
                "86400",
                "actions=",
                "restart/5000/restart/5000/restart/30000",
            ],
            cancellationToken
        );
        await Commands.RunChecked(Sc, ["failureflag", Installation.ServiceName, "1"], cancellationToken);
    }

    // sc.exe needs the space after each option=, so each option and its value are separate arguments.
    private static string[] RegistrationOptions =>
        [
            "binPath=",
            Installation.ServiceExecutable,
            "start=",
            "auto",
            "obj=",
            "LocalSystem",
            "DisplayName=",
            Installation.DisplayName,
        ];

    // Matches the English sc.exe keys: development tool, English Windows only.
    private static string? ReadValue(string output, string key) =>
        output
            .Split('\n')
            .FirstOrDefault(line => line.TrimStart().StartsWith(key, StringComparison.Ordinal))
            ?.Split(':')
            .ElementAtOrDefault(1)
            ?.Trim();

    private static ServiceState ParseState(string output)
    {
        var tokens = ReadValue(output, "STATE")
            ?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return tokens is [var code, ..] && int.TryParse(code, out var number)
            ? number switch
            {
                StoppedCode => ServiceState.Stopped,
                RunningCode => ServiceState.Running,
                _ => ServiceState.Other,
            }
            : throw new ScriptFailure(
                $"Cannot read the service state from sc.exe output:{Environment.NewLine}{output}"
            );
    }
}

internal static class Folders
{
    public static void Delete(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ScriptFailure($"Cannot delete {path}: {exception.Message}");
        }
    }

    public static void DeleteIfEmpty(string path)
    {
        if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
            Delete(path);
    }
}

internal static class Uninstaller
{
    private static readonly string EventLogKey =
        $@"HKLM\SYSTEM\CurrentControlSet\Services\EventLog\Application\{Installation.EventLogSource}";

    public static async Task<int> Uninstall(DataHandling data, CancellationToken cancellationToken)
    {
        await RemoveService(cancellationToken);
        DeleteFolders(data);
        await RemoveEventLogSource(cancellationToken);
        Console.WriteLine(
            data == DataHandling.Purge
                ? $"Data deleted: {Installation.DataRoot}"
                : $"Data kept: {Installation.DataRoot}"
        );
        return 0;
    }

    private static void DeleteFolders(DataHandling data)
    {
        if (data == DataHandling.Purge)
        {
            Folders.Delete(Installation.Root);
            return;
        }

        Folders.Delete(Installation.ServiceFolder);
        Folders.Delete(Installation.AgentFolder);
        Folders.DeleteIfEmpty(Installation.Root);
    }

    private static async Task RemoveService(CancellationToken cancellationToken)
    {
        if (await ServiceControl.Query(cancellationToken) == ServiceState.NotInstalled)
        {
            Console.WriteLine($"Service {Installation.ServiceName} is not installed.");
            return;
        }

        await ServiceControl.StopIfRunning(cancellationToken);
        await ServiceControl.Delete(cancellationToken);
        Console.WriteLine($"Service {Installation.ServiceName} removed.");
    }

    private static async Task RemoveEventLogSource(CancellationToken cancellationToken)
    {
        var exists = await Commands.Run("reg.exe", ["query", EventLogKey], cancellationToken);
        if (exists.ExitCode == 0)
            await Commands.RunChecked("reg.exe", ["delete", EventLogKey, "/f"], cancellationToken);
    }
}

internal static class Installer
{
    private const string ServiceProject = "windows/GameOver.Windows.Service/GameOver.Windows.Service.csproj";
    private const string AgentProject = "windows/GameOver.Windows.Agent/GameOver.Windows.Agent.csproj";

    // The build and the data root check run before the installed service is touched, so a failure in either leaves it running.
    public static async Task<int> Install(CancellationToken cancellationToken)
    {
        await Dotnet(["build", ServiceProject, "-c", "Release"], cancellationToken);
        await Dotnet(["build", AgentProject, "-c", "Release"], cancellationToken);
        EnsureDataRoot();
        await ServiceControl.Disable(cancellationToken);
        await ServiceControl.StopIfRunning(cancellationToken);
        await Publish(ServiceProject, Installation.ServiceFolder, cancellationToken);
        await Publish(AgentProject, Installation.AgentFolder, cancellationToken);
        await Register(cancellationToken);
        Report();
        return 0;
    }

    private static void EnsureDataRoot()
    {
        var outcome = DataRootProtections
            .Create(StartupAdapters.CreateFileSystem())
            .Ensure(Installation.DataRoot) switch
        {
            DataRootCreated => "created",
            DataRootVerified => "verified",
            DataRootRejectedError rejected => throw Rejected(rejected.Defect),
            null => throw new UnreachableException(),
        };
        Console.WriteLine($"Data root {outcome}: {Installation.DataRoot}");
    }

    private static ScriptFailure Rejected(DataRootDefect defect) =>
        new(
            $"Data root rejected ({defect.Describe()}): {Installation.DataRoot}. "
                + "Check the folder and restore its permissions, or run uninstall --purge and install again."
        );

    private static Task Dotnet(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        Commands.RunChecked("dotnet", arguments, cancellationToken);

    private static Task Publish(string project, string folder, CancellationToken cancellationToken)
    {
        Folders.Delete(folder);
        return Dotnet(["publish", project, "-c", "Release", "--no-build", "-o", folder], cancellationToken);
    }

    private static async Task Register(CancellationToken cancellationToken)
    {
        await ServiceControl.Register(cancellationToken);
        await ServiceControl.ConfigureRecovery(cancellationToken);
        await ServiceControl.Start(cancellationToken);
        await ServiceControl.WaitFor(ServiceState.Running, cancellationToken);
    }

    private static void Report()
    {
        Console.WriteLine($"Service: {Installation.ServiceFolder}");
        Console.WriteLine($"Agent: {Installation.AgentFolder}");
        Console.WriteLine($"Data: {Installation.DataRoot}");
        Console.WriteLine($"Service {Installation.ServiceName} is running.");
    }
}
