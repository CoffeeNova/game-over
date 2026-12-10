using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests;

public sealed class GameOverFactory : WebApplicationFactory<Program>
{
    // WebApplicationFactory defaults to Development, where the host reads the developer's user secrets (ADR-0019).
    private const string DefaultEnvironment = "Testing";
    private const string PublicBaseUrlKey = "Identity:EmailVerification:PublicBaseUrl";

    // Valid SMTP settings so the host starts; the port is unused, so a send in a test fails and only logs.
    private static readonly Dictionary<string, string?> _defaultSettings = new()
    {
        ["IdentityProvider:Authority"] = "https://issuer.test",
        ["IdentityProvider:Audience"] = "gameover-api-test",
        ["IdentityProvider:ParentClientId"] = "web-panel-test",
        ["Notifications:Smtp:Host"] = "localhost",
        ["Notifications:Smtp:Port"] = "1",
        ["Notifications:Smtp:Security"] = "None",
        ["Notifications:Smtp:SenderAddress"] = "no-reply@gameover.test",
    };

    private readonly string? _connectionString;
    private readonly Action<IServiceCollection>? _configureServices;
    private readonly IReadOnlyDictionary<string, string?>? _settings;
    private readonly string _environmentName;

    public GameOverFactory(
        string? connectionString,
        Action<IServiceCollection>? configureServices = null,
        IReadOnlyDictionary<string, string?>? settings = null,
        string environmentName = DefaultEnvironment
    )
    {
        _connectionString = connectionString;
        _configureServices = configureServices;
        _settings = settings;
        _environmentName = environmentName;
    }

    internal static IReadOnlyDictionary<string, string?> DefaultSettings => _defaultSettings;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ConfigureEnvironment(builder);
        // Static web assets (the theme CSS) are served from the build output only in Development or a published app.
        builder.UseStaticWebAssets();
        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(DefaultSettings));
        builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection([new(PublicBaseUrlKey, PublicBaseUrl)])
        );
        if (_connectionString is not null)
        {
            builder.ConfigureAppConfiguration(configuration =>
                configuration.AddInMemoryCollection([new("Database:ConnectionString", _connectionString)])
            );
        }

        if (_settings is not null)
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(_settings));

        if (_configureServices is not null)
            builder.ConfigureTestServices(_configureServices);
    }

    // The link base must be https outside Development and Testing.
    private string PublicBaseUrl =>
        _environmentName is "Development" or "Testing" ? "http://localhost" : "https://localhost";

    private void ConfigureEnvironment(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environmentName);
        // Development turns these on by default; keep them outside Development so tests still catch DI mistakes.
        builder.UseDefaultServiceProvider(options =>
        {
            options.ValidateScopes = true;
            options.ValidateOnBuild = true;
        });
    }
}
