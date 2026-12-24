using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Web.Host.IntegrationTests;

// The running panel host on Kestrel. Its log records are captured at every level.
internal sealed class PanelHostFactory : WebApplicationFactory<Program>
{
    private static readonly Dictionary<string, string?> _defaultSettings = new()
    {
        ["Oidc:Authority"] = "https://issuer.test",
        ["Oidc:ClientId"] = "web-panel-test",
        ["Oidc:ClientSecret"] = "web-panel-secret",
        ["Oidc:AudienceScope"] = "urn:test:audience",
        ["Panel:Origin"] = PanelOrigin,
        ["Api:BaseAddress"] = "https://api.test",
    };

    // The defaults without the omitted key, so a value from a lower configuration source would show through.
    private readonly IEnumerable<KeyValuePair<string, string?>> _defaults;
    private readonly IReadOnlyDictionary<string, string?> _settings;
    private readonly Action<IServiceCollection>? _configureServices;

    public const string PanelOrigin = "https://panel.test";

    // WebApplicationFactory defaults to Development, where the host reads the developer's user secrets (ADR-0019).
    private const string EnvironmentName = "Testing";

    public PanelHostFactory(
        IReadOnlyDictionary<string, string?>? settings = null,
        Action<IServiceCollection>? configureServices = null,
        string? omit = null
    )
    {
        _defaults = _defaultSettings.Where(setting => setting.Key != omit);
        _settings = settings ?? new Dictionary<string, string?>();
        _configureServices = configureServices;
        UseKestrel(0);
    }

    public IReadOnlyList<FakeLogRecord> Logs() => Services.GetRequiredService<FakeLogCollector>().GetSnapshot();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ConfigureEnvironment(builder);
        // Static web assets are served from the build output only in Development or a published app.
        builder.UseStaticWebAssets();
        builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(_defaults).AddInMemoryCollection(_settings)
        );
        builder.ConfigureTestServices(services =>
        {
            services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddFakeLogging());
            // Cookies are never encrypted with the key ring of the developer's Windows profile.
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            _configureServices?.Invoke(services);
        });
    }

    private static void ConfigureEnvironment(IWebHostBuilder builder)
    {
        builder.UseEnvironment(EnvironmentName);
        // Development turns these on by default; keep them outside Development so tests still catch DI mistakes.
        builder.UseDefaultServiceProvider(options =>
        {
            options.ValidateScopes = true;
            options.ValidateOnBuild = true;
        });
    }
}
