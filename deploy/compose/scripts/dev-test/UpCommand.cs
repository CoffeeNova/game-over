using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;

internal sealed class UpCommand
{
    private readonly Checkout _checkout;
    private readonly StateStore _store;
    private readonly ApiHost _api;
    private readonly ComposeStack _stack;

    public UpCommand(Checkout checkout, StateStore store, ApiHost api)
    {
        _checkout = checkout;
        _store = store;
        _api = api;
        _stack = new ComposeStack(checkout);
    }

    // Holds the lock to the end, so that no other command sees a half-started environment.
    public async Task<int> Run(CancellationToken cancellationToken)
    {
        using var locked = await _store.Lock(cancellationToken);
        RequireSameCheckout(locked.State);
        await RequireFreePort(locked.State?.Api, cancellationToken);
        await Settings.RequireAll(_checkout, cancellationToken);

        var state = locked.State ?? await NewState(cancellationToken);
        state.Commit = _checkout.Commit;
        await locked.Save(state);

        Console.WriteLine("Starting the stack. The first start takes about a minute.");
        await _stack.Start(cancellationToken);
        await EnsureDatabase(locked, state, cancellationToken);
        await StartApi(locked, state, cancellationToken);
        await PrintResult(state, cancellationToken);
        return 0;
    }

    private void RequireSameCheckout(TestState? state)
    {
        if (state is not null && !_checkout.IsRoot(state.CheckoutRoot))
            throw new ScriptFailure(
                $"The test environment belongs to {state.CheckoutRoot}. Run the down command first, from any checkout."
            );
    }

    private static async Task RequireFreePort(ApiProcess? api, CancellationToken cancellationToken)
    {
        var listeners = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();
        if (ApiHost.IsRunning(api) || listeners.All(listener => listener.Port != ApiHost.Port))
            return;

        var owner = OperatingSystem.IsWindows() ? await PortOwner(cancellationToken) : null;
        var holder = owner is null ? "another process" : $"the process {owner}";
        throw new ScriptFailure($"Port {ApiHost.Port} is in use by {holder}. Stop it first.");
    }

    // Lines of netstat: protocol, local address, remote address, state (translated by Windows), process ID.
    private static async Task<string?> PortOwner(CancellationToken cancellationToken)
    {
        var output = await Command.Run("netstat", ["-ano"], cancellationToken);
        var id = output
            .Split('\n')
            .Select(line => line.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Where(columns => columns is ["TCP", var local, var remote, _, _] && IsListener(local, remote))
            .Select(columns => int.Parse(columns[4], CultureInfo.InvariantCulture))
            .FirstOrDefault();
        try
        {
            using var process = Process.GetProcessById(id);
            return $"{process.ProcessName} ({id})";
        }
        // The process exited in between.
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static bool IsListener(string local, string remote) =>
        local.EndsWith($":{ApiHost.Port}", StringComparison.Ordinal) && remote.EndsWith(":0", StringComparison.Ordinal);

    private async Task<TestState> NewState(CancellationToken cancellationToken) =>
        new()
        {
            CheckoutRoot = _checkout.Root,
            Commit = _checkout.Commit,
            ServicesRunningBefore = await _stack.RunningServices(cancellationToken),
        };

    private static async Task EnsureDatabase(LockedState locked, TestState state, CancellationToken cancellationToken)
    {
        var exists = await TestDatabase.Exists(cancellationToken);
        if (exists && !state.DatabaseCreated)
            throw new ScriptFailure(
                $"The database {TestDatabase.Name} is left from a lost run. Run the down command first."
            );

        state.DatabaseCreated = true;
        await locked.Save(state);
        if (!exists)
            await TestDatabase.Create(cancellationToken);
    }

    private async Task StartApi(LockedState locked, TestState state, CancellationToken cancellationToken)
    {
        await ApiHost.Stop(state.Api, cancellationToken);
        Console.WriteLine("Building the API.");
        await _api.Publish(cancellationToken);
        await _api.Migrate(cancellationToken);
        state.Api = await _api.Start(cancellationToken);
        await locked.Save(state);
        await _api.WaitUntilReady(state.Api, cancellationToken);
    }

    private async Task PrintResult(TestState state, CancellationToken cancellationToken)
    {
        var changes = await Checkout.HasUncommittedChanges(cancellationToken);
        Report.Line("API", $"{ApiHost.ApiUrl}, process {state.Api!.Id}");
        Report.Line("log", _store.LogPath);
        Report.Line("database", TestDatabase.Name);
        Report.Line("checkout", state.CheckoutRoot);
        Report.Line("commit", changes ? $"{state.Commit} with uncommitted changes" : state.Commit);
    }
}
