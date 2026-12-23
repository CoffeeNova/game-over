// Configures the dev compose Zitadel to the ADR-0024 baseline and stores the generated credentials. Development only.
// Usage and steps: docs/operations/local-development.md#identity-provider
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

var cancellationToken = CancellationToken.None;
return args switch
{
    ["init"] => await EnvFile.Create(cancellationToken),
    ["apply"] => await Bootstrap.Apply(cancellationToken),
    _ => Usage(),
};

static int Usage()
{
    Console.Error.WriteLine("Usage: dotnet run ../deploy/compose/scripts/zitadel-bootstrap.cs -- init | apply");
    return 2;
}

internal static class Target
{
    public const string ZitadelUrl = "http://localhost:8080";
    public const string PanelHostUrl = "http://localhost:5090";

    // Bruno's default System Browser callback: its hosted page forwards the code to the Bruno app (PKCE protects the code).
    public const string BrunoCallbackUrl = "https://oauth.usebruno.com/callback";
    public const string ProjectName = "GameOver";
    public const string WebPanelName = "web-panel";
    public const string ApiServiceAccount = "gameover-api";
    public const string ApiServiceAccountRole = "ORG_USER_MANAGER";
    public const string SmtpDescription = "Mailpit";
    public const string DefaultLanguage = "en";
    public const string ApiSecretsId = "gameover-host";
    public const string PanelSecretsId = "gameover-web-host";

    // Zitadel's tags for en-US, ru-RU, es-ES, pt-BR, zh-Hans, it-IT, fr-FR.
    public static readonly string[] Languages = ["en", "ru", "es", "pt", "zh", "it", "fr"];
}

internal static class SecretKeys
{
    public const string ApiAuthority = "IdentityProvider:Authority";
    public const string ApiAudience = "IdentityProvider:Audience";
    public const string ApiParentClientId = "IdentityProvider:ParentClientId";
    public const string ApiServiceAccountKey = "IdentityProvider:Management:ServiceAccountKey";
    public const string PanelAuthority = "Oidc:Authority";
    public const string PanelAudience = "Oidc:Audience";
    public const string PanelAudienceScope = "Oidc:AudienceScope";
    public const string PanelClientId = "Oidc:ClientId";
    public const string PanelClientSecret = "Oidc:ClientSecret";
}

internal static class Paths
{
    public static string RepositoryRoot => Path.GetFullPath(Path.Combine(ScriptDirectory, "..", "..", ".."));
    public static string ComposeFile => Path.Combine(RepositoryRoot, "deploy", "compose", "docker-compose.dev.yml");
    public static string EnvFile => Path.Combine(RepositoryRoot, "deploy", "compose", ".env");
    public static string BrunoEnv => Path.Combine(RepositoryRoot, "bruno", ".env");

    private static string ScriptDirectory =>
        AppContext.GetData("EntryPointFileDirectoryPath") as string
        ?? throw new InvalidOperationException("Run the script with dotnet run <file>.cs.");
}

internal static class Report
{
    public static void Line(string item, string outcome) => Console.WriteLine($"{item}: {outcome}");
}

internal static class EnvFile
{
    private const string Alphanumeric = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    private const string ZitadelTokenVolume = "gameover-dev_zitadel-bootstrap";

    // Zitadel encrypts its data with the masterkey and reads the admin password only on its first start,
    // so a new value for either does not fit data that already exists (BoundToData).
    // Zitadel checks the first admin password against its default policy: upper, lower, digit, and symbol.
    private static readonly GeneratedSetting[] GeneratedSettings =
    [
        new("ZITADEL_MASTERKEY", () => RandomNumberGenerator.GetString(Alphanumeric, 32), true),
        new("ZITADEL_ADMIN_PASSWORD", () => $"{RandomNumberGenerator.GetString(Alphanumeric, 24)}aA1-", true),
        new("ZITADEL_LOGIN_COOKIE_SECRET", () => RandomNumberGenerator.GetString(Alphanumeric, 48), false),
    ];

    // Adds the generated settings that are missing and never changes a line that exists.
    public static async Task<int> Create(CancellationToken cancellationToken)
    {
        var existing = File.Exists(Paths.EnvFile)
            ? await File.ReadAllTextAsync(Paths.EnvFile, cancellationToken)
            : string.Empty;
        var missing = GeneratedSettings.Where(setting => !Defines(existing, setting.Key)).ToList();
        if (missing.Count == 0)
        {
            Report.Line(Paths.EnvFile, "kept");
            return 0;
        }

        if (await WouldBreakZitadelData(missing, cancellationToken))
        {
            Console.Error.WriteLine(ZitadelDataExists(missing));
            return 1;
        }

        var added = missing.Select(setting => $"{setting.Key}={setting.Generate()}\n");
        var text = WithTrailingNewline(existing) + string.Concat(added);
        await File.WriteAllTextAsync(Paths.EnvFile, text, cancellationToken);
        foreach (var setting in missing)
            Report.Line($"{Paths.EnvFile} {setting.Key}", "added");

        return 0;
    }

    // The compose api container reads these. Single quotes keep a value literal in a Compose env file.
    public static async Task SetApiSettings(UserSecrets secrets, CancellationToken cancellationToken)
    {
        if (!File.Exists(Paths.EnvFile))
            throw new InvalidOperationException($"{Paths.EnvFile} is missing: run the init command first.");

        var settings = ApiSettings(secrets);
        var lines = await File.ReadAllLinesAsync(Paths.EnvFile, cancellationToken);
        string[] updated =
        [
            .. lines.Where(line => !settings.Keys.Any(key => line.StartsWith($"{key}=", StringComparison.Ordinal))),
            .. settings.Select(pair => $"{pair.Key}={Quoted(pair.Value)}"),
        ];
        if (lines.SequenceEqual(updated))
        {
            Report.Line($"{Paths.EnvFile} api settings", "unchanged");
            return;
        }

        await File.WriteAllTextAsync(Paths.EnvFile, string.Join('\n', updated) + "\n", cancellationToken);
        Report.Line($"{Paths.EnvFile} api settings", "written");
    }

    private static Dictionary<string, string> ApiSettings(UserSecrets secrets) =>
        new()
        {
            [EnvKeys.Audience] = Required(secrets, SecretKeys.ApiAudience),
            [EnvKeys.ParentClientId] = Required(secrets, SecretKeys.ApiParentClientId),
            // One line: the key file from Zitadel is indented JSON.
            [EnvKeys.ServiceAccountKey] = JsonNode
                .Parse(Required(secrets, SecretKeys.ApiServiceAccountKey))!
                .ToJsonString(),
        };

    private static string Required(UserSecrets secrets, string key) =>
        secrets.Get(key) ?? throw new InvalidOperationException($"User Secrets {Target.ApiSecretsId} miss {key}.");

    internal static string Quoted(string value) =>
        value.Contains('\'', StringComparison.Ordinal)
            ? throw new InvalidOperationException("A value for the env file contains a single quote.")
            : $"'{value}'";

    private static bool Defines(string text, string key) =>
        text.Split('\n').Any(line => line.StartsWith($"{key}=", StringComparison.Ordinal));

    private static string WithTrailingNewline(string text) =>
        text.Length == 0 || text.EndsWith('\n') ? text : text + "\n";

    private static async Task<bool> WouldBreakZitadelData(
        List<GeneratedSetting> missing,
        CancellationToken cancellationToken
    )
    {
        if (!missing.Any(setting => setting.BoundToData))
            return false;

        var volumes = await Command.Run(
            "docker",
            ["volume", "ls", "--quiet", "--filter", $"name=^{ZitadelTokenVolume}$"],
            cancellationToken
        );
        return volumes.Trim().Length > 0;
    }

    private static string ZitadelDataExists(List<GeneratedSetting> missing) => $"""
        Not written: {string.Join(", ", missing.Select(setting => setting.Key))} missing in {Paths.EnvFile},
        but the Docker volume {ZitadelTokenVolume} shows that Zitadel already ran.
        A new value does not fit its data. Restore the old file, or delete the Zitadel data and run init again:
        docs/operations/local-development.md#when-env-is-lost
        """;

    private sealed record GeneratedSetting(string Key, Func<string> Generate, bool BoundToData);
}

// Bruno reads these from bruno/.env (gitignored), so the client secret stays out of the repository.
internal static class BrunoSettings
{
    public static async Task Set(
        string projectId,
        string clientId,
        UserSecrets panelSecrets,
        CancellationToken cancellationToken
    )
    {
        var settings = new Dictionary<string, string>
        {
            [BrunoKeys.ProjectId] = projectId,
            [BrunoKeys.ClientId] = clientId,
            [BrunoKeys.ClientSecret] = Required(panelSecrets),
        };
        var lines = File.Exists(Paths.BrunoEnv) ? await File.ReadAllLinesAsync(Paths.BrunoEnv, cancellationToken) : [];
        string[] updated =
        [
            .. lines.Where(line => !settings.Keys.Any(key => line.StartsWith($"{key}=", StringComparison.Ordinal))),
            .. settings.Select(pair => $"{pair.Key}={EnvFile.Quoted(pair.Value)}"),
        ];
        if (lines.SequenceEqual(updated))
        {
            Report.Line($"{Paths.BrunoEnv} settings", "unchanged");
            return;
        }

        await File.WriteAllTextAsync(Paths.BrunoEnv, string.Join('\n', updated) + "\n", cancellationToken);
        Report.Line($"{Paths.BrunoEnv} settings", "written");
    }

    private static string Required(UserSecrets panelSecrets) =>
        panelSecrets.Get(SecretKeys.PanelClientSecret)
        ?? throw new InvalidOperationException(
            $"User Secrets {Target.PanelSecretsId} miss {SecretKeys.PanelClientSecret}."
        );
}

internal static class BrunoKeys
{
    public const string ProjectId = "IDENTITY_PROVIDER_PROJECT_ID";
    public const string ClientId = "WEB_PANEL_CLIENT_ID";
    public const string ClientSecret = "WEB_PANEL_CLIENT_SECRET";
}

internal static class EnvKeys
{
    public const string Audience = "IDENTITY_PROVIDER_AUDIENCE";
    public const string ParentClientId = "IDENTITY_PROVIDER_PARENT_CLIENT_ID";
    public const string ServiceAccountKey = "IDENTITY_PROVIDER_SERVICE_ACCOUNT_KEY";
}

internal static class Bootstrap
{
    public static async Task<int> Apply(CancellationToken cancellationToken)
    {
        using var zitadel = new ZitadelClient(await AdminToken.Read(cancellationToken));
        await InstanceSettings.Apply(zitadel, cancellationToken);
        await Smtp.Ensure(zitadel, cancellationToken);
        var projectId = await Project.Ensure(zitadel, cancellationToken);
        var clientId = await WebPanel.Ensure(zitadel, projectId, cancellationToken);
        var apiSecrets = await ApiServiceAccount.Ensure(zitadel, projectId, clientId, cancellationToken);
        await EnvFile.SetApiSettings(apiSecrets, cancellationToken);
        var panelSecrets = await UserSecrets.Load(Target.PanelSecretsId, cancellationToken);
        await BrunoSettings.Set(projectId, clientId, panelSecrets, cancellationToken);
        return 0;
    }
}

internal static class AdminToken
{
    private const string TokenPath = "zitadel:/zitadel/admin/admin.pat";

    public static async Task<string> Read(CancellationToken cancellationToken)
    {
        var file = Path.GetTempFileName();
        try
        {
            await Command.Run("docker", ["compose", "-f", Paths.ComposeFile, "cp", TokenPath, file], cancellationToken);
            return (await File.ReadAllTextAsync(file, cancellationToken)).Trim();
        }
        finally
        {
            File.Delete(file);
        }
    }
}

internal static class InstanceSettings
{
    private const string TokenLifetimesPath = "/admin/v1/settings/oidc";
    private const string LockoutPath = "/admin/v1/policies/lockout";
    private const string LoginPath = "/admin/v1/policies/login";
    private const string ComplexityPath = "/admin/v1/policies/password/complexity";

    public static async Task Apply(ZitadelClient zitadel, CancellationToken cancellationToken)
    {
        await Ensure(zitadel, "token lifetimes", TokenLifetimesPath, "settings", TokenLifetimes, cancellationToken);
        await Ensure(zitadel, "lockout", LockoutPath, "policy", Lockout, cancellationToken);
        await Ensure(zitadel, "login policy", LoginPath, "policy", Login, cancellationToken);
        await Ensure(zitadel, "password complexity", ComplexityPath, "policy", Complexity, cancellationToken);
        await EnsureLanguages(zitadel, cancellationToken);
        await EnsureDefaultLanguage(zitadel, cancellationToken);
    }

    // Access tokens 15 minutes for parents and machine users; parent refresh tokens 14 days idle.
    private static JsonObject TokenLifetimes =>
        new() { ["accessTokenLifetime"] = "900s", ["refreshTokenIdleExpiration"] = "1209600s" };

    // Zitadel's lockout is permanent until an administrator unlocks the user, so it stays off (ADR-0024).
    private static JsonObject Lockout => new() { ["maxPasswordAttempts"] = "0", ["maxOtpAttempts"] = "0" };

    private static JsonObject Login =>
        new()
        {
            ["allowUsernamePassword"] = true,
            ["allowRegister"] = true,
            ["ignoreUnknownUsernames"] = true,
        };

    // Closest to the product policy (owner decision of 2026-12-10): at least 8 characters with a digit.
    private static JsonObject Complexity =>
        new()
        {
            ["minLength"] = "8",
            ["hasUppercase"] = false,
            ["hasLowercase"] = false,
            ["hasNumber"] = true,
            ["hasSymbol"] = false,
        };

    private static async Task Ensure(
        ZitadelClient zitadel,
        string item,
        string path,
        string property,
        JsonObject desired,
        CancellationToken cancellationToken
    )
    {
        var current = (await zitadel.Get(path, cancellationToken))[property]?.AsObject() ?? [];
        if (!Json.Differs(current, desired))
        {
            Report.Line(item, "unchanged");
            return;
        }

        await zitadel.Put(path, Json.Overlay(current, desired), cancellationToken);
        Report.Line(item, "updated");
    }

    private static async Task EnsureLanguages(ZitadelClient zitadel, CancellationToken cancellationToken)
    {
        var current = await zitadel.Get("/admin/v1/restrictions", cancellationToken);
        if (Json.SameSet(current["allowedLanguages"], Json.Array(Target.Languages)))
        {
            Report.Line("allowed languages", "unchanged");
            return;
        }

        var body = new JsonObject { ["allowedLanguages"] = new JsonObject { ["list"] = Json.Array(Target.Languages) } };
        await zitadel.Put("/admin/v1/restrictions", body, cancellationToken);
        Report.Line("allowed languages", "updated");
    }

    private static async Task EnsureDefaultLanguage(ZitadelClient zitadel, CancellationToken cancellationToken)
    {
        var current = await zitadel.Get("/admin/v1/languages/default", cancellationToken);
        if (current["language"]?.GetValue<string>() == Target.DefaultLanguage)
        {
            Report.Line("default language", "unchanged");
            return;
        }

        await zitadel.Put($"/admin/v1/languages/default/{Target.DefaultLanguage}", [], cancellationToken);
        Report.Line("default language", "updated");
    }
}

internal static class Smtp
{
    private const string ActiveState = "EMAIL_PROVIDER_ACTIVE";

    public static async Task Ensure(ZitadelClient zitadel, CancellationToken cancellationToken)
    {
        var provider = await Find(zitadel, cancellationToken);
        var id = provider?["id"]?.GetValue<string>();
        if (id is null)
            id = await Create(zitadel, cancellationToken);
        else
            await Update(zitadel, id, provider!["smtp"]?.AsObject() ?? [], cancellationToken);

        if (provider?["state"]?.GetValue<string>() == ActiveState)
            return;

        await zitadel.Post($"/admin/v1/email/{id}/_activate", [], cancellationToken);
        Report.Line("SMTP provider", "activated");
    }

    private static JsonObject Desired =>
        new()
        {
            ["senderAddress"] = "no-reply@gameover.local",
            ["senderName"] = "Game Over",
            ["tls"] = false,
            ["host"] = "mailpit:1025",
        };

    private static async Task<JsonObject?> Find(ZitadelClient zitadel, CancellationToken cancellationToken)
    {
        var response = await zitadel.Post("/admin/v1/email/_search", [], cancellationToken);
        return Json.Results(response)
            .FirstOrDefault(provider => provider["description"]?.GetValue<string>() == Target.SmtpDescription);
    }

    private static async Task<string> Create(ZitadelClient zitadel, CancellationToken cancellationToken)
    {
        var body = Json.Overlay(Desired, new JsonObject { ["description"] = Target.SmtpDescription });
        var response = await zitadel.Post("/admin/v1/email/smtp", body, cancellationToken);
        Report.Line("SMTP provider", "created");
        return response["id"]!.GetValue<string>();
    }

    private static async Task Update(
        ZitadelClient zitadel,
        string id,
        JsonObject current,
        CancellationToken cancellationToken
    )
    {
        if (!Json.Differs(current, Desired))
        {
            Report.Line("SMTP provider", "unchanged");
            return;
        }

        var body = Json.Overlay(Desired, new JsonObject { ["description"] = Target.SmtpDescription });
        await zitadel.Put($"/admin/v1/email/smtp/{id}", body, cancellationToken);
        Report.Line("SMTP provider", "updated");
    }
}

internal static class Project
{
    public static async Task<string> Ensure(ZitadelClient zitadel, CancellationToken cancellationToken)
    {
        var search = new JsonObject
        {
            ["queries"] = new JsonArray(Json.NameQuery("nameQuery", "name", Target.ProjectName)),
        };
        var found = Json.Results(await zitadel.Post("/management/v1/projects/_search", search, cancellationToken));
        if (found.FirstOrDefault()?["id"]?.GetValue<string>() is { } id)
        {
            Report.Line($"project {Target.ProjectName}", "unchanged");
            return id;
        }

        var body = new JsonObject { ["name"] = Target.ProjectName };
        var created = await zitadel.Post("/management/v1/projects", body, cancellationToken);
        Report.Line($"project {Target.ProjectName}", "created");
        return created["id"]!.GetValue<string>();
    }
}

internal static class WebPanel
{
    public static async Task<string> Ensure(
        ZitadelClient zitadel,
        string projectId,
        CancellationToken cancellationToken
    )
    {
        var secrets = await UserSecrets.Load(Target.PanelSecretsId, cancellationToken);
        var app = await Find(zitadel, projectId, cancellationToken);
        var client = app is null
            ? await Create(zitadel, projectId, cancellationToken)
            : await Converge(zitadel, projectId, app, secrets, cancellationToken);

        await secrets.Set(SecretKeys.PanelAuthority, Target.ZitadelUrl, cancellationToken);
        await secrets.Set(SecretKeys.PanelAudience, projectId, cancellationToken);
        await secrets.Set(SecretKeys.PanelAudienceScope, AudienceScope(projectId), cancellationToken);
        await secrets.Set(SecretKeys.PanelClientId, client.ClientId, cancellationToken);
        if (client.ClientSecret is not null)
            await secrets.Set(SecretKeys.PanelClientSecret, client.ClientSecret, cancellationToken);
        return client.ClientId;
    }

    // Zitadel puts a project into the audience of an access token only when the client asks for this scope.
    private static string AudienceScope(string projectId) => $"urn:zitadel:iam:org:project:id:{projectId}:aud";

    // A web client may use http redirect URIs only in dev mode.
    private static JsonObject Desired =>
        new()
        {
            ["redirectUris"] = Json.Array([$"{Target.PanelHostUrl}/signin-oidc", Target.BrunoCallbackUrl]),
            ["postLogoutRedirectUris"] = Json.Array([$"{Target.PanelHostUrl}/signout-callback-oidc"]),
            ["responseTypes"] = Json.Array(["OIDC_RESPONSE_TYPE_CODE"]),
            ["grantTypes"] = Json.Array(["OIDC_GRANT_TYPE_AUTHORIZATION_CODE", "OIDC_GRANT_TYPE_REFRESH_TOKEN"]),
            ["appType"] = "OIDC_APP_TYPE_WEB",
            ["authMethodType"] = "OIDC_AUTH_METHOD_TYPE_BASIC",
            ["accessTokenType"] = "OIDC_TOKEN_TYPE_JWT",
            ["devMode"] = true,
        };

    private static async Task<JsonObject?> Find(
        ZitadelClient zitadel,
        string projectId,
        CancellationToken cancellationToken
    )
    {
        var search = new JsonObject
        {
            ["queries"] = new JsonArray(Json.NameQuery("nameQuery", "name", Target.WebPanelName)),
        };
        var response = await zitadel.Post(
            $"/management/v1/projects/{projectId}/apps/_search",
            search,
            cancellationToken
        );
        return Json.Results(response).FirstOrDefault();
    }

    private static async Task<WebPanelClient> Create(
        ZitadelClient zitadel,
        string projectId,
        CancellationToken cancellationToken
    )
    {
        var body = Json.Overlay(Desired, new JsonObject { ["name"] = Target.WebPanelName });
        var created = await zitadel.Post($"/management/v1/projects/{projectId}/apps/oidc", body, cancellationToken);
        Report.Line($"client {Target.WebPanelName}", "created");
        return new(created["clientId"]!.GetValue<string>(), created["clientSecret"]!.GetValue<string>());
    }

    private static async Task<WebPanelClient> Converge(
        ZitadelClient zitadel,
        string projectId,
        JsonObject app,
        UserSecrets secrets,
        CancellationToken cancellationToken
    )
    {
        var appId = app["id"]!.GetValue<string>();
        var config = app["oidcConfig"]!.AsObject();
        var clientId = config["clientId"]!.GetValue<string>();
        await UpdateConfig(zitadel, $"/management/v1/projects/{projectId}/apps/{appId}", config, cancellationToken);
        if (secrets.Get(SecretKeys.PanelClientId) == clientId && secrets.Get(SecretKeys.PanelClientSecret) is not null)
            return new(clientId, null);

        var path = $"/management/v1/projects/{projectId}/apps/{appId}/oidc_config/_generate_client_secret";
        var generated = await zitadel.Post(path, [], cancellationToken);
        Report.Line($"client {Target.WebPanelName} secret", "regenerated: not in User Secrets");
        return new(clientId, generated["clientSecret"]!.GetValue<string>());
    }

    private static async Task UpdateConfig(
        ZitadelClient zitadel,
        string appPath,
        JsonObject config,
        CancellationToken cancellationToken
    )
    {
        if (!Json.Differs(config, Desired))
        {
            Report.Line($"client {Target.WebPanelName}", "unchanged");
            return;
        }

        await zitadel.Put($"{appPath}/oidc_config", Desired, cancellationToken);
        Report.Line($"client {Target.WebPanelName}", "updated");
    }

    private sealed record WebPanelClient(string ClientId, string? ClientSecret);
}

internal static class ApiServiceAccount
{
    private const string MembersPath = "/management/v1/orgs/me/members";

    public static async Task<UserSecrets> Ensure(
        ZitadelClient zitadel,
        string projectId,
        string clientId,
        CancellationToken cancellationToken
    )
    {
        var secrets = await UserSecrets.Load(Target.ApiSecretsId, cancellationToken);
        var userId = await EnsureUser(zitadel, cancellationToken);
        await EnsureRole(zitadel, userId, cancellationToken);
        await EnsureKey(zitadel, userId, secrets, cancellationToken);
        await secrets.Set(SecretKeys.ApiAuthority, Target.ZitadelUrl, cancellationToken);
        await secrets.Set(SecretKeys.ApiAudience, projectId, cancellationToken);
        await secrets.Set(SecretKeys.ApiParentClientId, clientId, cancellationToken);
        return secrets;
    }

    private static string Item => $"service account {Target.ApiServiceAccount}";

    private static async Task<string> EnsureUser(ZitadelClient zitadel, CancellationToken cancellationToken)
    {
        var query = Json.NameQuery("userNameQuery", "userName", Target.ApiServiceAccount);
        var search = new JsonObject { ["queries"] = new JsonArray(query) };
        var found = Json.Results(await zitadel.Post("/management/v1/users/_search", search, cancellationToken));
        if (found.FirstOrDefault()?["id"]?.GetValue<string>() is { } id)
        {
            Report.Line(Item, "unchanged");
            return id;
        }

        var created = await zitadel.Post("/management/v1/users/machine", NewUser, cancellationToken);
        Report.Line(Item, "created");
        return created["userId"]!.GetValue<string>();
    }

    private static JsonObject NewUser =>
        new()
        {
            ["userName"] = Target.ApiServiceAccount,
            ["name"] = "Game Over API",
            ["description"] = "Management API calls of the Game Over API (E02-F05-S03, E02-F05-S06)",
            ["accessTokenType"] = "ACCESS_TOKEN_TYPE_JWT",
        };

    // ORG_USER_MANAGER grants user.write (machine users, metadata, keys, deactivation), user.delete, and
    // session.delete in the organization of the parents and devices, and nothing on the instance.
    private static async Task EnsureRole(ZitadelClient zitadel, string userId, CancellationToken cancellationToken)
    {
        var roles = new JsonObject { ["roles"] = Json.Array([Target.ApiServiceAccountRole]) };
        var member = await FindMember(zitadel, userId, cancellationToken);
        if (member is null)
        {
            var body = Json.Overlay(roles, new JsonObject { ["userId"] = userId });
            await zitadel.Post(MembersPath, body, cancellationToken);
            Report.Line($"{Item} role", "created");
            return;
        }

        if (Json.SameSet(member["roles"], roles["roles"]))
        {
            Report.Line($"{Item} role", "unchanged");
            return;
        }

        await zitadel.Put($"{MembersPath}/{userId}", roles, cancellationToken);
        Report.Line($"{Item} role", "updated");
    }

    private static async Task<JsonObject?> FindMember(
        ZitadelClient zitadel,
        string userId,
        CancellationToken cancellationToken
    )
    {
        var query = new JsonObject { ["userIdQuery"] = new JsonObject { ["userId"] = userId } };
        var search = new JsonObject { ["queries"] = new JsonArray(query) };
        var response = await zitadel.Post($"{MembersPath}/_search", search, cancellationToken);
        return Json.Results(response).FirstOrDefault();
    }

    private static async Task EnsureKey(
        ZitadelClient zitadel,
        string userId,
        UserSecrets secrets,
        CancellationToken cancellationToken
    )
    {
        var keysPath = $"/management/v1/users/{userId}/keys";
        var existing = Json.Results(await zitadel.Post($"{keysPath}/_search", [], cancellationToken))
            .Select(key => key["id"]!.GetValue<string>())
            .ToList();
        var storedKeyId = StoredKeyId(secrets);
        var keepKeyId =
            storedKeyId is not null && existing.Contains(storedKeyId)
                ? storedKeyId
                : await AddKey(zitadel, keysPath, secrets, cancellationToken);

        foreach (var stale in existing.Where(keyId => keyId != keepKeyId))
        {
            await zitadel.Delete($"{keysPath}/{stale}", cancellationToken);
            Report.Line($"{Item} key {stale}", "removed");
        }
    }

    private static string? StoredKeyId(UserSecrets secrets) =>
        secrets.Get(SecretKeys.ApiServiceAccountKey) is { } json
            ? JsonNode.Parse(json)?["keyId"]?.GetValue<string>()
            : null;

    private static async Task<string> AddKey(
        ZitadelClient zitadel,
        string keysPath,
        UserSecrets secrets,
        CancellationToken cancellationToken
    )
    {
        var body = new JsonObject { ["type"] = "KEY_TYPE_JSON" };
        var created = await zitadel.Post(keysPath, body, cancellationToken);
        var keyFile = Encoding.UTF8.GetString(Convert.FromBase64String(created["keyDetails"]!.GetValue<string>()));
        await secrets.Set(SecretKeys.ApiServiceAccountKey, keyFile, cancellationToken);
        Report.Line($"{Item} key", "created");
        return created["keyId"]!.GetValue<string>();
    }
}

internal sealed class ZitadelClient : IDisposable
{
    private readonly HttpClient _http;

    public ZitadelClient(string token)
    {
        _http = new HttpClient { BaseAddress = new Uri(Target.ZitadelUrl) };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public Task<JsonObject> Get(string path, CancellationToken cancellationToken) =>
        Send(HttpMethod.Get, path, null, cancellationToken);

    public Task<JsonObject> Post(string path, JsonObject body, CancellationToken cancellationToken) =>
        Send(HttpMethod.Post, path, body, cancellationToken);

    public Task<JsonObject> Put(string path, JsonObject body, CancellationToken cancellationToken) =>
        Send(HttpMethod.Put, path, body, cancellationToken);

    public Task<JsonObject> Delete(string path, CancellationToken cancellationToken) =>
        Send(HttpMethod.Delete, path, null, cancellationToken);

    public void Dispose() => _http.Dispose();

    private async Task<JsonObject> Send(
        HttpMethod method,
        string path,
        JsonObject? body,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (body is not null)
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await _http.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"{method} {path} failed with {(int)response.StatusCode}: {text}");

        return JsonNode.Parse(text)?.AsObject() ?? [];
    }
}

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

internal static class Command
{
    // The arguments may carry secrets, so a failure reports the program and its error output only.
    public static async Task<string> Run(
        string fileName,
        IEnumerable<string> arguments,
        CancellationToken cancellationToken
    )
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"{fileName} did not start.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{fileName} exited with {process.ExitCode}: {await error}");

        return await output;
    }
}

internal static class Json
{
    // Zitadel's JSON leaves out fields that have their protobuf default value.
    private static readonly HashSet<string> ProtoDefaults =
    [
        "false",
        "0",
        "\"0\"",
        "[]",
        "\"OIDC_APP_TYPE_WEB\"",
        "\"OIDC_AUTH_METHOD_TYPE_BASIC\"",
    ];

    private static readonly HashSet<string> ReadOnlyFields =
    [
        "details",
        "isDefault",
        "secondFactors",
        "multiFactors",
        "idps",
    ];

    public static JsonArray Array(IEnumerable<string> values) => [.. values.Select(value => JsonValue.Create(value))];

    public static JsonObject NameQuery(string queryName, string field, string value) =>
        new()
        {
            [queryName] = new JsonObject { [field] = value, ["method"] = "TEXT_QUERY_METHOD_EQUALS" },
        };

    public static IEnumerable<JsonObject> Results(JsonObject response) =>
        response["result"]?.AsArray().Select(item => item!.AsObject()) ?? [];

    public static bool Differs(JsonObject current, JsonObject desired) =>
        desired.Any(pair => !Same(current[pair.Key], pair.Value));

    public static bool SameSet(JsonNode? current, JsonNode? desired) => Sorted(current).SequenceEqual(Sorted(desired));

    public static JsonObject Overlay(JsonObject current, JsonObject desired)
    {
        var result = new JsonObject();
        foreach (var (key, value) in current.Where(pair => !ReadOnlyFields.Contains(pair.Key)))
            result[key] = value?.DeepClone();

        foreach (var (key, value) in desired)
            result[key] = value?.DeepClone();

        return result;
    }

    private static bool Same(JsonNode? current, JsonNode? desired) =>
        current switch
        {
            null => desired is null || ProtoDefaults.Contains(desired.ToJsonString()),
            JsonArray => SameSet(current, desired),
            _ => JsonNode.DeepEquals(current, desired),
        };

    private static IEnumerable<string> Sorted(JsonNode? node) =>
        node is JsonArray array
            ? array.Select(item => item?.ToJsonString() ?? "null").Order(StringComparer.Ordinal)
            : [];
}
