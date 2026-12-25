using Microsoft.Extensions.Configuration;

namespace GameOver.Server.E2ETests.Provider;

// The values the bootstrap writes for the API and the web panel. Reports key names only, never a value.
internal sealed class UserSecretsSnapshot
{
    private readonly IReadOnlyDictionary<string, string?> _values;

    public UserSecretsSnapshot(IReadOnlyDictionary<string, string?> values)
    {
        _values = values;
    }

    public static UserSecretsSnapshot Read()
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets("gameover-host")
            .AddUserSecrets("gameover-web-host")
            .Build();
        return new UserSecretsSnapshot(configuration.AsEnumerable().ToDictionary());
    }

    public string? Get(string key) => _values.GetValueOrDefault(key);

    public IReadOnlyList<string> FindChangedKeys(UserSecretsSnapshot other) =>
        [
            .. _values
                .Keys.Union(other._values.Keys)
                .Where(key => _values.ContainsKey(key) != other._values.ContainsKey(key) || Get(key) != other.Get(key))
                .Order(StringComparer.Ordinal),
        ];
}
