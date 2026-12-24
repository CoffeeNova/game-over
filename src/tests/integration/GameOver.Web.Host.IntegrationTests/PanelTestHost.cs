using GameOver.Web.Host.IntegrationTests.Forwarding;
using GameOver.Web.Host.IntegrationTests.Provider;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Web.Host.IntegrationTests;

// The panel host with an identity provider and an API of its own.
internal sealed class PanelTestHost : IAsyncDisposable
{
    private readonly List<PanelBrowser> _browsers = [];

    public const string AudienceScope = "urn:test:audience";
    public const string SessionCookie = "__Host-Http-gameover";

    private PanelTestHost(FakeProvider provider, StubApi api, PanelHostFactory factory)
    {
        Provider = provider;
        Api = api;
        Factory = factory;
    }

    public FakeProvider Provider { get; }

    public StubApi Api { get; }

    public PanelHostFactory Factory { get; }

    // Two hosts with the same keys accept each other's session cookies.
    public static async Task<PanelTestHost> Start(
        IReadOnlyDictionary<string, string?>? settings = null,
        IDataProtectionProvider? keys = null,
        TimeProvider? clock = null
    )
    {
        var provider = await FakeProvider.Start();
        var api = await StubApi.Start();
        var all = Settings(provider, api);
        foreach (var setting in settings ?? new Dictionary<string, string?>())
            all[setting.Key] = setting.Value;

        var sessionKeys = keys ?? new EphemeralDataProtectionProvider();
        var factory = new PanelHostFactory(all, services =>
            services.AddSingleton(sessionKeys).AddSingleton(clock ?? TimeProvider.System)
        );
        factory.StartServer();
        return new PanelTestHost(provider, api, factory);
    }

    public PanelBrowser NewBrowser(IReadOnlyDictionary<string, string>? cookies = null)
    {
        var address = Factory.ClientOptions.BaseAddress.GetLeftPart(UriPartial.Authority);
        var browser = new PanelBrowser(address, cookies ?? new Dictionary<string, string>());
        _browsers.Add(browser);
        return browser;
    }

    public async Task<PanelBrowser> SignedInBrowser()
    {
        var browser = NewBrowser();
        using var response = await browser.SignIn();
        response.Headers.Location.ShouldNotBeNull().OriginalString.ShouldBe("/");
        return browser;
    }

    // Only the access token of the sign-in lives this long; renewed ones live as long as the provider says.
    public async Task<PanelBrowser> SignedInBrowser(TimeSpan accessTokenLifetime)
    {
        var usual = Provider.AccessTokenLifetime;
        Provider.AccessTokenLifetime = accessTokenLifetime;
        var browser = await SignedInBrowser();
        Provider.AccessTokenLifetime = usual;
        return browser;
    }

    public IReadOnlyList<FakeLogRecord> Logs() => Factory.Logs();

    // No record at any level holds a code, a token, a cookie, or account data.
    public void AssertLogsArePrivate(PanelBrowser browser)
    {
        var texts = Logs().SelectMany(LogCapture.Texts).ToList();
        string[] secrets =
        [
            .. Provider.PrivateValues,
            .. browser
                .Cookies.Where(cookie => cookie.Key.StartsWith(SessionCookie, StringComparison.Ordinal))
                .Select(cookie => cookie.Value),
            FakeProvider.ClientSecret,
            FakeProvider.PrivateErrorDescription,
        ];
        texts.ShouldNotBeEmpty();
        foreach (var secret in secrets)
            texts.Where(text => text.Contains(secret, StringComparison.OrdinalIgnoreCase)).ShouldBeEmpty();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var browser in _browsers)
            browser.Dispose();

        await Provider.DisposeAsync();
        await Factory.DisposeAsync();
        await Api.DisposeAsync();
    }

    private static Dictionary<string, string?> Settings(FakeProvider provider, StubApi api) =>
        new()
        {
            ["Oidc:Authority"] = provider.Address,
            ["Oidc:AllowInsecureHttp"] = "true",
            ["Oidc:ClientId"] = FakeProvider.ClientId,
            ["Oidc:ClientSecret"] = FakeProvider.ClientSecret,
            ["Oidc:AudienceScope"] = AudienceScope,
            ["Api:BaseAddress"] = api.Address,
            ["Api:AllowInsecureHttp"] = "true",
        };
}
