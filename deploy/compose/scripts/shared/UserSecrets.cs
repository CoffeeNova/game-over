using System.Text.Json.Nodes;

internal sealed class UserSecrets
{
    private readonly string _id;
    private readonly JsonObject _values;
    private const string BeginMarker = "//BEGIN";
    private const string EndMarker = "//END";

    private UserSecrets(string id, JsonObject values)
    {
        _id = id;
        _values = values;
    }

    public static async Task<UserSecrets> Load(string id, CancellationToken cancellationToken)
    {
        var output = await Command.Run("dotnet", ["user-secrets", "list", "--json", "--id", id], cancellationToken);
        var start = output.IndexOf(BeginMarker, StringComparison.Ordinal);
        var end = output.IndexOf(EndMarker, StringComparison.Ordinal);
        var json = start < 0 || end < start ? "{}" : output[(start + BeginMarker.Length)..end];
        return new UserSecrets(id, JsonNode.Parse(json)?.AsObject() ?? []);
    }

    public string? Get(string key) => _values[key]?.GetValue<string>();

    public async Task Set(string key, string value, CancellationToken cancellationToken)
    {
        if (Get(key) == value)
            return;

        await Command.Run("dotnet", ["user-secrets", "set", key, value, "--id", _id], cancellationToken);
        _values[key] = value;
        Report.Line($"User Secrets {_id} {key}", "written");
    }
}
