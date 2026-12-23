internal sealed class StatusCommand
{
    private readonly StateStore _store;

    public StatusCommand(StateStore store) => _store = store;

    public async Task<int> Run(CancellationToken cancellationToken)
    {
        using var locked = await _store.Lock(cancellationToken);
        if (locked.State is not { } state)
        {
            Console.WriteLine("No test environment.");
            return 0;
        }

        PrintEnvironment(state);
        foreach (var (index, parent) in state.Parents.Index())
            Report.Line(
                $"parent {index + 1}",
                $"{parent.ParentId ?? "no account"}, family {parent.FamilyId ?? "none"}"
            );

        foreach (var (index, device) in state.Devices.Index())
            Report.Line($"PC {index + 1}", Describe(device));

        return 0;
    }

    private void PrintEnvironment(TestState state)
    {
        var api = state.Api is null
            ? "not started"
            : $"process {state.Api.Id}, {(ApiHost.IsRunning(state.Api) ? "running" : "not running")}";
        Report.Line("checkout", state.CheckoutRoot);
        Report.Line("commit", state.Commit);
        Report.Line("API", api);
        Report.Line("log", Path.Combine(_store.Folder, "api.log"));
        Report.Line("database", TestDatabase.Name);
    }

    private static string Describe(TestDevice device)
    {
        var parent = device.ParentNumber is { } number ? $"parent {number}" : "confirmed by hand";
        return device.DeviceId is null
            ? $"started, pairing {device.PairingId}"
            : $"paired, device {device.DeviceId}, {parent}";
    }
}
