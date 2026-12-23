using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

// A PC is a key and a device record to the server, so this needs no Windows.
internal sealed class FakeDeviceCommand
{
    private const string PairingRequestsPath = "/api/v1/devices/pairing-requests";
    private const string Pending = "pending";
    private const string Paired = "paired";
    private const int KeySize = 2048;
    private static readonly TimeSpan PollTimeout = TimeSpan.FromSeconds(30);
    private readonly StateStore _store;
    private readonly TestTokens _tokens;

    public FakeDeviceCommand(StateStore store)
    {
        _store = store;
        _tokens = new TestTokens(store);
    }

    public async Task<int> Pair(int? parent, CancellationToken cancellationToken)
    {
        var (parentNumber, familyId) = await FindFamily(parent, cancellationToken);
        var parentToken = await _tokens.ForParent(parentNumber, cancellationToken);
        var started = await Start(parentNumber, cancellationToken);
        await Confirm(started, familyId, parentToken, cancellationToken);

        var deadline = DateTimeOffset.UtcNow + PollTimeout;
        var status = await ReadStatus(started.PairingId, cancellationToken);
        while (status.Text("status") == Pending && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(started.Interval, cancellationToken);
            status = await ReadStatus(started.PairingId, cancellationToken);
        }

        return await Complete(started.Number, status, cancellationToken);
    }

    public async Task<int> StartOnly(CancellationToken cancellationToken)
    {
        await RequireApi(cancellationToken);
        var started = await Start(parentNumber: null, cancellationToken);
        Report.Line($"PC {started.Number}", $"started, pairing {started.PairingId}");
        // What a PC shows on its screen; the only code of the flow that is printed.
        Report.Line("code", $"{started.UserCode}, expires at {started.ExpiresAt}");
        return 0;
    }

    public async Task<int> Finish(int number, CancellationToken cancellationToken)
    {
        var state = await RequireApi(cancellationToken);
        var status = await ReadStatus(state.Device(number).PairingId, cancellationToken);
        return await Complete(number, status, cancellationToken);
    }

    private async Task<TestState> RequireApi(CancellationToken cancellationToken)
    {
        var state = await _store.Read(cancellationToken);
        ApiHost.RequireRunning(state);
        return state;
    }

    private async Task<(int Parent, string FamilyId)> FindFamily(int? parent, CancellationToken cancellationToken)
    {
        var state = await RequireApi(cancellationToken);
        if (state.Parents.Count == 0)
            throw new ScriptFailure("There is no parent to pair with. Run the parent command first.");

        var number = parent ?? state.Parents.Count;
        return state.Parent(number).FamilyId is { } familyId
            ? (number, familyId)
            : throw new ScriptFailure(
                $"Parent {number} has no family. Run the parent command, or choose another one with --parent."
            );
    }

    private async Task<StartedPairing> Start(int? parentNumber, CancellationToken cancellationToken)
    {
        using var key = RSA.Create(KeySize);
        var body = new JsonObject
        {
            ["publicKey"] = key.ExportSubjectPublicKeyInfoPem(),
            ["osVersion"] = "Windows 11",
            ["clientVersion"] = "1.2.3",
        };
        using var api = new ApiClient();
        var reply = await api.Post("Starting the pairing", PairingRequestsPath, body, cancellationToken);
        var device = new TestDevice
        {
            PairingId = reply.Text("pairingId"),
            PrivateKeyPem = key.ExportPkcs8PrivateKeyPem(),
            ParentNumber = parentNumber,
        };
        var number = await Add(device, cancellationToken);
        var interval = TimeSpan.FromSeconds(reply["interval"]!.Integer());
        return new StartedPairing(number, device.PairingId, reply.Text("userCode"), reply.Text("expiresAt"), interval);
    }

    private Task<int> Add(TestDevice device, CancellationToken cancellationToken) =>
        _store.Update(
            state =>
            {
                state.Devices.Add(device);
                return Task.FromResult(state.Devices.Count);
            },
            cancellationToken
        );

    // Never repeated: each failed confirmation uses one of three attempts.
    private static async Task Confirm(
        StartedPairing started,
        string familyId,
        string parentToken,
        CancellationToken cancellationToken
    )
    {
        var body = new JsonObject
        {
            ["familyId"] = familyId,
            ["userCode"] = started.UserCode,
            ["name"] = $"Test PC {started.Number}",
        };
        using var api = new ApiClient(parentToken);
        await api.Post("Confirming the pairing", "/api/v1/devices/pairings", body, cancellationToken);
    }

    private static async Task<JsonObject> ReadStatus(string pairingId, CancellationToken cancellationToken)
    {
        using var api = new ApiClient();
        var reply = await api.Get($"{PairingRequestsPath}/{pairingId}", cancellationToken);
        return reply.Status == HttpStatusCode.NotFound
            ? throw new ScriptFailure($"The API does not know the pairing {pairingId}.")
            : ApiClient.Require("Reading the pairing", reply);
    }

    private async Task<int> Complete(int number, JsonObject status, CancellationToken cancellationToken)
    {
        var identity = status.Text("status") switch
        {
            Paired when status["identity"] is JsonObject value => value,
            Pending => throw new ScriptFailure($"The pairing of PC {number} is not confirmed yet."),
            var other => throw new ScriptFailure($"The pairing of PC {number} cannot be finished: {other}."),
        };
        await _store.Update(state => state.Device(number).Keep(identity), cancellationToken);
        await _store.Update(
            async state =>
            {
                var device = state.Device(number);
                device.Keep(await DeviceTokens.Request(device, cancellationToken));
                return true;
            },
            cancellationToken
        );
        Report.Line($"PC {number}", $"paired, device {identity.Text("deviceId")}");
        return 0;
    }

    private sealed record StartedPairing(
        int Number,
        string PairingId,
        string UserCode,
        string ExpiresAt,
        TimeSpan Interval
    );
}
