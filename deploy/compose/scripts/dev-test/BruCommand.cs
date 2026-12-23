using System.Diagnostics;

internal sealed class BruCommand
{
    private const string CliPackage = "@usebruno/cli@4.4.0";
    private const string ApiAddress = "baseUrl";
    private const string IdentityProviderAddress = "identityProviderUrl";

    // The requests send tokens to the first and the client secret to the second.
    private static readonly string[] FixedVariables = [ApiAddress, IdentityProviderAddress];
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
        RefuseOtherHosts(invocation.Variables);
        var collection = Path.GetFullPath(invocation.Collection ?? Path.Combine(_checkout.Root, "bruno"));
        var request = FindRequest(collection, invocation.Request);
        var state = await _store.Read(cancellationToken);
        ApiHost.RequireRunning(state);

        BrunoVariable[] variables =
        [
            new(ApiAddress, ApiHost.ApiUrl),
            new(IdentityProviderAddress, DevEnvironment.ZitadelUrl),
            .. await ParentVariables(state, invocation.Parent, cancellationToken),
            .. await DeviceVariables(state, invocation.Device, cancellationToken),
            .. invocation.Variables,
        ];
        using var environment = await BrunoEnvironment.Create(collection, _store.Folder, variables, cancellationToken);
        return await Command.Attach(CliStartInfo(collection, request, environment.FilePath), cancellationToken);
    }

    private static void RefuseOtherHosts(IReadOnlyList<BrunoVariable> variables)
    {
        if (variables.FirstOrDefault(variable => FixedVariables.Contains(variable.Name)) is { } variable)
            throw new ScriptFailure($"{variable.Name} cannot be changed: the tokens stay on this machine.");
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
        var token = await Token(chosen, $"parent {number}", () => _tokens.ForParent(number, cancellationToken));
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

        var token = await Token(chosen, $"PC {number}", () => _tokens.ForDevice(number, cancellationToken));
        var deviceId = state.Device(number).DeviceId ?? string.Empty;
        return [new BrunoVariable("deviceAccessToken", token), new BrunoVariable("deviceId", deviceId)];
    }

    // A default that lost its access, such as an unpaired PC, must not block requests that do not need it.
    private static async Task<string> Token(int? chosen, string owner, Func<Task<string>> request)
    {
        try
        {
            return await request();
        }
        catch (Exception failure) when (chosen is null && failure is (ScriptFailure or HttpRequestException))
        {
            Console.Error.WriteLine($"Continuing without a token of {owner}: {failure.Message}");
            return string.Empty;
        }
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
