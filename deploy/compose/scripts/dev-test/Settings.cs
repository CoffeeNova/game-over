internal sealed record PanelClient(string ProjectId, string ClientId, string ClientSecret);

// The values that zitadel-bootstrap.cs wrote. Messages name keys, never values.
internal static class Settings
{
    private const string ApiSecretsId = "gameover-host";
    private const string PanelSecretsId = "gameover-web-host";
    private const string PanelAudience = "Oidc:Audience";
    private const string PanelClientId = "Oidc:ClientId";
    private const string PanelClientSecret = "Oidc:ClientSecret";
    private const string SetUp = "See docs/operations/local-development.md#set-up.";

    private static readonly string[] EnvKeys =
    [
        "ZITADEL_MASTERKEY",
        "ZITADEL_ADMIN_PASSWORD",
        "ZITADEL_LOGIN_COOKIE_SECRET",
    ];

    private static readonly string[] ApiKeys =
    [
        "IdentityProvider:Audience",
        "IdentityProvider:ParentClientId",
        "IdentityProvider:Management:ServiceAccountKey",
    ];

    private static readonly string[] PanelKeys = [PanelAudience, PanelClientId, PanelClientSecret];

    public static async Task RequireAll(Checkout checkout, CancellationToken cancellationToken)
    {
        await RequireEnvFile(checkout.EnvFile, cancellationToken);
        await Load(ApiSecretsId, ApiKeys, cancellationToken);
        await Load(PanelSecretsId, PanelKeys, cancellationToken);
    }

    public static async Task<PanelClient> LoadPanelClient(CancellationToken cancellationToken)
    {
        var secrets = await Load(PanelSecretsId, PanelKeys, cancellationToken);
        return new PanelClient(
            secrets.Get(PanelAudience)!,
            secrets.Get(PanelClientId)!,
            secrets.Get(PanelClientSecret)!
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
