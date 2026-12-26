using Microsoft.Extensions.Configuration;

namespace GameOver.Server.E2ETests.Settings;

internal sealed record E2ESettings(
    Uri Authority,
    Uri MailpitBaseUrl,
    Uri ApiBaseUrl,
    string ClientId,
    string ClientSecret,
    string ProjectId
)
{
    public const string ClientOrigin = "http://localhost:5090";
    public const string RedirectUri = $"{ClientOrigin}/signin-oidc";
    public const string PostLogoutRedirectUri = $"{ClientOrigin}/signout-callback-oidc";

    private static readonly string[] _requiredKeys = ["Oidc:ClientId", "Oidc:ClientSecret", "Oidc:Audience"];

    public static bool IsClientUrl(string url) => url.StartsWith($"{ClientOrigin}/", StringComparison.Ordinal);

    public static IConfiguration LoadConfiguration() =>
        new ConfigurationBuilder().AddUserSecrets("gameover-web-host").AddEnvironmentVariables().Build();

    public static IReadOnlyList<string> FindMissingKeys(IConfiguration configuration) =>
        [.. _requiredKeys.Where(key => string.IsNullOrWhiteSpace(configuration[key]))];

    public static E2ESettings Read(IConfiguration configuration)
    {
        var missing = FindMissingKeys(configuration);
        if (missing.Count > 0)
            throw new InvalidOperationException($"Missing settings: {string.Join(", ", missing)}");

        return new E2ESettings(
            new Uri(configuration["E2E:IdentityProvider:Authority"] ?? "http://localhost:8080"),
            new Uri(configuration["E2E:Mailpit:BaseUrl"] ?? "http://localhost:8025"),
            new Uri(configuration["E2E:Api:BaseUrl"] ?? "http://localhost:5081"),
            configuration["Oidc:ClientId"]!,
            configuration["Oidc:ClientSecret"]!,
            configuration["Oidc:Audience"]!
        );
    }

    // Holds the client secret.
    public override string ToString() => nameof(E2ESettings);
}
