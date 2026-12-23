using System.Diagnostics;

internal sealed class BruCommand
{
    private const string CliPackage = "@usebruno/cli@4.4.0";
    private readonly Checkout _checkout;
    private readonly StateStore _store;
    private readonly TestTokens _tokens;

    public BruCommand(Checkout checkout, StateStore store)
    {
        _checkout = checkout;
        _store = store;
        _tokens = new TestTokens(store);
    }

    // Does not hold the lock while the request runs, so that several requests can run at the same time.
    public async Task<int> Run(BruInvocation invocation, CancellationToken cancellationToken)
    {
        var collection = Path.GetFullPath(invocation.Collection ?? Path.Combine(_checkout.Root, "bruno"));
        var request = FindRequest(collection, invocation.Request);
        var state = await _store.Read(cancellationToken);
        ApiHost.RequireRunning(state);

        BrunoVariable[] variables =
        [
            new("baseUrl", ApiHost.ApiUrl),
            .. await ParentVariables(state, invocation.Parent, cancellationToken),
            .. await DeviceVariables(state, invocation.Device, cancellationToken),
            .. invocation.Variables,
        ];
        using var environment = await BrunoEnvironment.Create(collection, _store.Folder, variables, cancellationToken);
        return await Command.Attach(CliStartInfo(collection, request, environment.FilePath), cancellationToken);
    }

    private static string FindRequest(string collection, string request)
    {
        var path = Path.GetFullPath(Path.Combine(collection, request));
        var relative = Path.GetRelativePath(collection, path);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) || !File.Exists(path))
            throw new ScriptFailure($"There is no request {request} in {collection}.");

        return relative;
    }

    private async Task<BrunoVariable[]> ParentVariables(
        TestState state,
        int? chosen,
        CancellationToken cancellationToken
    )
    {
        var number = chosen ?? state.Parents.Count;
        if (number == 0)
            return [];

        var familyId = state.Parent(number).FamilyId ?? string.Empty;
        var token = await _tokens.ForParent(number, cancellationToken);
        return [new BrunoVariable("parentAccessToken", token), new BrunoVariable("familyId", familyId)];
    }

    // A PC that only started its pairing has no token and is never the default.
    private async Task<BrunoVariable[]> DeviceVariables(
        TestState state,
        int? chosen,
        CancellationToken cancellationToken
    )
    {
        var number = chosen ?? state.Devices.FindLastIndex(device => device.AccessToken is not null) + 1;
        if (number == 0)
            return [];

        var token = await _tokens.ForDevice(number, cancellationToken);
        var deviceId = state.Device(number).DeviceId ?? string.Empty;
        return [new BrunoVariable("deviceAccessToken", token), new BrunoVariable("deviceId", deviceId)];
    }

    private static ProcessStartInfo CliStartInfo(string collection, string request, string environmentFile)
    {
        string[] arguments = ["--yes", CliPackage, "run", request, "--env-file", environmentFile];
        return new ProcessStartInfo(FindNpx(), arguments) { WorkingDirectory = collection };
    }

    // npx.cmd looks for its files next to itself, and started without a path it takes the working directory for that.
    private static string FindNpx()
    {
        var name = OperatingSystem.IsWindows() ? "npx.cmd" : "npx";
        var folders = Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator) ?? [];
        return folders.Select(folder => Path.Combine(folder, name)).FirstOrDefault(File.Exists)
            ?? throw new ScriptFailure($"{name} is not on PATH. Install Node.js.");
    }
}
