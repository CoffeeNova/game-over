using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

// Holds tokens and private keys: never print it or a value from it that StatusCommand does not print.
internal sealed class TestState
{
    public required string CheckoutRoot { get; init; }
    public required string Commit { get; set; }
    public required List<string> ServicesRunningBefore { get; init; }
    public bool DatabaseCreated { get; set; }
    public ApiProcess? Api { get; set; }
    public List<TestParent> Parents { get; init; } = [];
    public List<TestDevice> Devices { get; init; } = [];

    public TestParent Parent(int number) => Find(Parents, number, "parent");

    public TestDevice Device(int number) => Find(Devices, number, "PC");

    private static T Find<T>(List<T> items, int number, string kind) =>
        number >= 1 && number <= items.Count
            ? items[number - 1]
            : throw new ScriptFailure($"There is no {kind} {number}: the status command lists what exists.");
}

internal sealed record ApiProcess(int Id, DateTimeOffset StartedAt);

internal sealed class TestParent
{
    public required string UserId { get; init; }
    public string? ParentId { get; set; }
    public string? FamilyId { get; set; }
    public string? AccessToken { get; set; }
    public string? RefreshToken { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }

    public void Keep(ParentTokens tokens)
    {
        AccessToken = tokens.AccessToken;
        RefreshToken = tokens.RefreshToken;
        ExpiresAt = tokens.ExpiresAt;
    }
}

internal sealed class TestDevice
{
    public required string PairingId { get; init; }
    public required string PrivateKeyPem { get; init; }
    public int? ParentNumber { get; init; }
    public string? DeviceId { get; set; }
    public string? Subject { get; set; }
    public string? KeyId { get; set; }
    public string? TokenEndpoint { get; set; }
    public string? AssertionAudience { get; set; }
    public List<string>? Scopes { get; set; }
    public string? AccessToken { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }

    public void Keep(DeviceToken token)
    {
        AccessToken = token.AccessToken;
        ExpiresAt = token.ExpiresAt;
    }

    public void Keep(JsonObject identity)
    {
        DeviceId = identity.Text("deviceId");
        Subject = identity.Text("subject");
        KeyId = identity.Text("keyId");
        TokenEndpoint = identity.Text("tokenEndpoint");
        AssertionAudience = identity.Text("assertionAudience");
        Scopes = [.. identity["scopes"]!.AsArray().Select(scope => scope!.GetValue<string>())];
    }
}

// File-based apps turn reflection-based serialization off, so the serializer needs a generated context.
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(TestState))]
internal sealed partial class TestStateJson : JsonSerializerContext;
