internal sealed class DownCommand
{
    private const string DatabaseItem = $"database {TestDatabase.Name}";
    private readonly StateStore _store;
    private readonly ComposeStack _stack;

    public DownCommand(Checkout checkout, StateStore store)
    {
        _store = store;
        _stack = new ComposeStack(checkout);
    }

    // Holds the lock to the end, so that no other command creates a user that is not removed.
    public async Task<int> Run(CancellationToken cancellationToken)
    {
        using var locked = await _store.Lock(cancellationToken);
        if (locked.State is not { } state)
            return await RemoveLostRun(cancellationToken);

        var removed = await Remove(state, cancellationToken);
        if (removed && await Step("state", () => DeleteState(locked), cancellationToken))
            return 0;

        Console.Error.WriteLine("Not everything was removed. The state is kept: run the down command again.");
        return 1;
    }

    // The database holds the subjects of the paired PCs, so it stays until their users are gone.
    private async Task<bool> Remove(TestState state, CancellationToken cancellationToken)
    {
        var stopped = await Step("API", () => StopApi(state, cancellationToken), cancellationToken);
        var provided = await Step("stack", () => _stack.EnsureProvider(cancellationToken), cancellationToken);
        var dropped =
            stopped
            && provided
            && await Step("users", () => RemoveUsers(state, cancellationToken), cancellationToken)
            && await Step(DatabaseItem, () => DropDatabase(cancellationToken), cancellationToken);
        return await Step("services", () => StopServices(state, cancellationToken), cancellationToken) && dropped;
    }

    private static async Task<bool> Step(string item, Func<Task> action, CancellationToken cancellationToken)
    {
        try
        {
            await action();
            return true;
        }
        // The next steps still run, and the state is kept for another try.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            Console.Error.WriteLine($"{item}: failed: {exception.Message}");
            return false;
        }
    }

    private static async Task StopApi(TestState state, CancellationToken cancellationToken)
    {
        var running = ApiHost.IsRunning(state.Api);
        await ApiHost.Stop(state.Api, cancellationToken);
        Report.Line("API", running ? "stopped" : "was not running");
    }

    // The PCs come from the database, because a pairing confirmed by hand also creates a user.
    private static async Task RemoveUsers(TestState state, CancellationToken cancellationToken)
    {
        var subjects = await TestDatabase.DeviceSubjects(cancellationToken);
        string[] userIds = [.. state.Parents.Select(parent => parent.UserId).Union(subjects)];
        if (userIds.Length > 0)
            await ZitadelUsers.Delete(userIds, cancellationToken);
        Report.Line("users", $"{state.Parents.Count} parents and {subjects.Count} PCs removed from Zitadel");
    }

    private static async Task DropDatabase(CancellationToken cancellationToken)
    {
        await TestDatabase.Drop(cancellationToken);
        Report.Line(DatabaseItem, "dropped");
    }

    private async Task StopServices(TestState state, CancellationToken cancellationToken)
    {
        var stopped = await _stack.StopAllExcept(state.ServicesRunningBefore, cancellationToken);
        Report.Line("services", stopped.Count == 0 ? "kept, they ran before" : $"stopped {string.Join(", ", stopped)}");
    }

    private static Task DeleteState(LockedState locked)
    {
        locked.DeleteFolder();
        Report.Line("state", "deleted");
        return Task.CompletedTask;
    }

    private static async Task<int> RemoveLostRun(CancellationToken cancellationToken)
    {
        if (!await TestDatabase.IsServerRunning(cancellationToken))
        {
            Console.Error.WriteLine(
                $"No test environment. PostgreSQL is not running, so a left {DatabaseItem} cannot be dropped."
            );
            return 1;
        }

        if (await TestDatabase.Exists(cancellationToken))
            await DropDatabase(cancellationToken);
        Console.WriteLine("No test environment. If one was lost, its users in Zitadel cannot be found and stay.");
        return 0;
    }
}
