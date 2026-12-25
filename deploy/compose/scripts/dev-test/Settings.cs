internal sealed record PanelClient(string ProjectId, string ClientId, string ClientSecret);

// The values that zitadel-bootstrap.cs wrote. Messages name keys, never values.
internal static class Settings
{
    private const string SetUp = "See docs/operations/server-development.md#set-up.";

    private static readonly string[] EnvKeys =
    [
        ZitadelSettingKeys.Masterkey,
        ZitadelSettingKeys.AdminPassword,
        ZitadelSettingKeys.LoginCookieSecret,
    ];

    private static readonly string[] ApiKeys =
    [
        SecretKeys.ApiAudience,
        SecretKeys.ApiParentClientId,
        SecretKeys.ApiServiceAccountKey,
    ];

    private static readonly string[] PanelKeys =
    [
        SecretKeys.PanelAudience,
        SecretKeys.PanelClientId,
        SecretKeys.PanelClientSecret,
    ];

    public static async Task RequireAll(Checkout checkout, CancellationToken cancellationToken)
    {
        await RequireEnvFile(checkout.EnvFile, cancellationToken);
        await Load(DevEnvironment.ApiSecretsId, ApiKeys, cancellationToken);
        await Load(DevEnvironment.PanelSecretsId, PanelKeys, cancellationToken);
    }

    public static async Task<PanelClient> LoadPanelClient(CancellationToken cancellationToken)
    {
        var secrets = await Load(DevEnvironment.PanelSecretsId, PanelKeys, cancellationToken);
        return new PanelClient(
            secrets.Get(SecretKeys.PanelAudience)!,
            secrets.Get(SecretKeys.PanelClientId)!,
            secrets.Get(SecretKeys.PanelClientSecret)!
        );
    }

    private static async Task RequireEnvFile(string path, CancellationToken cancellationToken)
    {
        var lines = File.Exists(path) ? await File.ReadAllLinesAsync(path, cancellationToken) : [];
        Require(path, EnvKeys, key => lines.Any(line => line.StartsWith($"{key}=", StringComparison.Ordinal)));
    }

    private static async Task<UserSecrets> Load(string id, string[] keys, CancellationToken cancellationToken)
    {
        var secrets = await UserSecrets.Load(id, cancellationToken);
        Require($"User Secrets {id}", keys, key => !string.IsNullOrEmpty(secrets.Get(key)));
        return secrets;
    }

    private static void Require(string source, string[] keys, Func<string, bool> exists)
    {
        var missing = keys.Where(key => !exists(key)).ToList();
        if (missing.Count > 0)
            throw new ScriptFailure($"Missing in {source}: {string.Join(", ", missing)}. {SetUp}");
    }
}
