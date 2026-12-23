using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json.Nodes;

// The API runs from a published copy, so the build output of the checkout stays free for tests and builds.
internal sealed class ApiHost
{
    public const int Port = 5080;
    public const string ApiUrl = "http://localhost:5080";
    private const string ApiProfile = "GameOver.Host";
    private const string MigrateCommand = "migrate";
    private const string CleanupCommand = "cleanup";
    private const int ReportedLogLines = 30;

    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan StartTimeTolerance = TimeSpan.FromSeconds(1);
    private readonly Checkout _checkout;
    private readonly StateStore _store;

    public ApiHost(Checkout checkout, StateStore store)
    {
        _checkout = checkout;
        _store = store;
    }

    private string HostFolder => Path.Combine(_store.Folder, "host");

    public static bool IsRunning(ApiProcess? recorded)
    {
        using var process = Find(recorded);
        return process is not null;
    }

    // Another API on the same port could use the developer's database.
    public static void RequireRunning(TestState state)
    {
        if (!IsRunning(state.Api))
            throw new ScriptFailure("The API is not running. Start it with the up command.");
    }

    public static async Task Stop(ApiProcess? recorded, CancellationToken cancellationToken)
    {
        using var process = Find(recorded);
        if (process is null)
            return;

        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync(cancellationToken);
    }

    public async Task Publish(CancellationToken cancellationToken)
    {
        if (Directory.Exists(HostFolder))
            Directory.Delete(HostFolder, recursive: true);

        string[] arguments = ["publish", Path.Combine(ProjectFolder(_checkout), "GameOver.Host.csproj"), "-c", "Debug"];
        // Without the first property the build rewrites the committed API contract. Without node reuse and the shared
        // compiler server, Ctrl+C ends no process that builds in other checkouts use.
        string[] options =
        [
            "-o",
            HostFolder,
            "-p:OpenApiGenerateDocumentsOnBuild=false",
            "-nodeReuse:false",
            "-p:UseSharedCompilation=false",
            "--nologo",
            "-v",
            "quiet",
        ];
        var startInfo = new ProcessStartInfo("dotnet", [.. arguments, .. options])
        {
            WorkingDirectory = _checkout.Workspace,
        };
        var result = await Command.Capture(startInfo, cancellationToken);
        if (result.ExitCode != 0)
            throw new ScriptFailure($"The API does not build:\n{Tail(result.Output + result.Error)}");
    }

    public async Task Migrate(CancellationToken cancellationToken)
    {
        var startInfo = await HostStartInfo(_checkout, MigrateCommand, [MigrateCommand], cancellationToken);
        var result = await Command.Capture(startInfo, cancellationToken);
        if (result.ExitCode != 0)
            throw new ScriptFailure($"migrate exited with {result.ExitCode}:\n{Tail(result.Output + result.Error)}");
    }

    // Does not hold the lock while the job runs, so that several jobs can run at the same time.
    public async Task<int> RunCleanup(CancellationToken cancellationToken)
    {
        var state = await _store.Read(cancellationToken);
        // The published API belongs to the checkout of up, so its settings do too.
        var checkout = _checkout with { Root = state.CheckoutRoot };
        var startInfo = await HostStartInfo(checkout, CleanupCommand, [CleanupCommand], cancellationToken);
        return await Command.Attach(startInfo, cancellationToken);
    }

    public async Task<ApiProcess> Start(CancellationToken cancellationToken)
    {
        var startInfo = await HostStartInfo(_checkout, ApiProfile, [], cancellationToken);
        using var log = File.OpenHandle(_store.LogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        startInfo.StartDetached = true;
        // Otherwise the API keeps the output pipe of the script open, and a caller that reads it waits forever.
        startInfo.InheritedHandles = [];
        startInfo.StandardOutputHandle = log;
        startInfo.StandardErrorHandle = log;
        using var process = Process.Start(startInfo) ?? throw new ScriptFailure("The API did not start.");
        return new ApiProcess(process.Id, process.StartTime);
    }

    public async Task WaitUntilReady(ApiProcess process, CancellationToken cancellationToken)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var deadline = DateTimeOffset.UtcNow + ReadyTimeout;
        while (DateTimeOffset.UtcNow < deadline && IsRunning(process))
        {
            if (await IsReady(http, cancellationToken))
                return;

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        var log = await ReadLog(cancellationToken);
        throw new ScriptFailure($"The API is not ready. Last lines of {_store.LogPath}:\n{Tail(log)}");
    }

    private static async Task<bool> IsReady(HttpClient http, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(new Uri($"{ApiUrl}/health/ready"), cancellationToken);
            return response.IsSuccessStatusCode;
        }
        // Not listening yet; the caller asks again until its deadline.
        catch (HttpRequestException)
        {
            return false;
        }
        // The client's own timeout, not Ctrl+C.
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static string ProjectFolder(Checkout checkout) =>
        Path.Combine(checkout.Workspace, "server", "host", "GameOver.Host");

    // The system can give the ID of a finished process to another program, so the start time has to match too.
    private static Process? Find(ApiProcess? recorded)
    {
        if (recorded is null)
            return null;

        Process? process = null;
        try
        {
            process = Process.GetProcessById(recorded.Id);
            if ((process.StartTime - recorded.StartedAt.LocalDateTime).Duration() < StartTimeTolerance)
                return process;
        }
        // No process has the ID, it has just exited, or it belongs to another user: not the recorded API.
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception)
        { }

        process?.Dispose();
        return null;
    }

    // Launch profiles do not apply to a published DLL, so its variables are read from the file.
    private async Task<ProcessStartInfo> HostStartInfo(
        Checkout checkout,
        string profileName,
        string[] arguments,
        CancellationToken cancellationToken
    )
    {
        var profile = await LaunchProfile(checkout, profileName, cancellationToken);
        var startInfo = new ProcessStartInfo("dotnet", [Path.Combine(HostFolder, "GameOver.Host.dll"), .. arguments])
        {
            WorkingDirectory = HostFolder,
        };
        foreach (var (name, value) in profile["environmentVariables"]!.AsObject())
            startInfo.Environment[name] = value!.GetValue<string>();

        startInfo.Environment["Database__ConnectionString"] = TestDatabase.ConnectionString;
        startInfo.Environment["ASPNETCORE_URLS"] = ApiUrl;
        return startInfo;
    }

    private static async Task<JsonObject> LaunchProfile(
        Checkout checkout,
        string name,
        CancellationToken cancellationToken
    )
    {
        var path = Path.Combine(ProjectFolder(checkout), "Properties", "launchSettings.json");
        var settings = JsonNode.Parse(await File.ReadAllTextAsync(path, cancellationToken));
        return settings?["profiles"]?[name]?.AsObject() ?? throw new ScriptFailure($"{path} has no profile {name}.");
    }

    private async Task<string> ReadLog(CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(_store.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private static string Tail(string text) => string.Join('\n', text.TrimEnd().Split('\n').TakeLast(ReportedLogLines));
}
