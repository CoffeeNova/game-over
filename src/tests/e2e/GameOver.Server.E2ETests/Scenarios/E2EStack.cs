using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Devices;
using GameOver.Server.E2ETests.Login;
using GameOver.Server.E2ETests.Mail;
using GameOver.Server.E2ETests.Oidc;
using GameOver.Server.E2ETests.Provider;
using GameOver.Server.E2ETests.Settings;
using GameOver.Server.E2ETests.Stack;
using Microsoft.Playwright;

[assembly: NonParallelizable]

namespace GameOver.Server.E2ETests.Scenarios;

[SetUpFixture]
internal sealed class E2EStack
{
    private static readonly HttpClient _http = new();
    private static readonly PasswordPacer _pacer = new(TimeProvider.System);
    private static string? _unavailableReason;
    private static E2ESettings? _settings;
    private static OidcClient? _oidc;
    private static Mailpit? _mail;
    private static ApiClient? _api;
    private static ZitadelAdmin? _admin;
    private static ExpiringPairing? _unconfirmedPairing;
    private static IPlaywright? _playwright;
    private static IBrowser? _browser;

    internal static HttpClient Http => _http;
    internal static PasswordPacer Pacer => _pacer;
    internal static E2ESettings Settings =>
        _settings ?? throw new InvalidOperationException("E2E stack is unavailable.");
    internal static OidcClient Oidc => _oidc ?? throw new InvalidOperationException("E2E stack is unavailable.");
    internal static Mailpit Mail => _mail ?? throw new InvalidOperationException("E2E stack is unavailable.");
    internal static ApiClient Api => _api ?? throw new InvalidOperationException("E2E stack is unavailable.");
    internal static IBrowser Browser => _browser ?? throw new InvalidOperationException("E2E stack is unavailable.");

    // Started with the run, so the real expiry of 10 minutes passes while other scenarios run. Never confirm it.
    internal static ExpiringPairing UnconfirmedPairing =>
        _unconfirmedPairing ?? throw new InvalidOperationException("E2E stack is unavailable.");

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var configuration = E2ESettings.LoadConfiguration();
        _unavailableReason = await StackProbe.FindUnavailableReason(configuration, _http, cancellationToken);
        if (_unavailableReason is not null)
            return;
        _settings = E2ESettings.Read(configuration);
        _oidc = await OidcClient.Discover(_http, _settings, cancellationToken);
        _mail = new Mailpit(_http, _settings.MailpitBaseUrl);
        _api = new ApiClient(_http, _settings.ApiBaseUrl);
        _unconfirmedPairing = await StartPairing(_api, cancellationToken);
        StartBrowserInstall();
        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        if (_browser is not null)
            await _browser.CloseAsync();
        _playwright?.Dispose();
        _unconfirmedPairing?.Pc.Dispose();
        _http.Dispose();
    }

    internal static void Require()
    {
        var decision = StackRequirement.Decide(
            _unavailableReason,
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS")
        );
        if (decision == StackDecision.Fail)
            Assert.Fail(_unavailableReason!);
        if (decision == StackDecision.Skip)
            Assert.Inconclusive(_unavailableReason!);
    }

    // The bootstrap's token of the instance owner, read as zitadel-bootstrap.cs does and kept in memory only.
    internal static async Task<ZitadelAdmin> Admin(CancellationToken cancellationToken)
    {
        if (_admin is not null)
            return _admin;
        var token = await ComposeStack.ReadFile("zitadel", "/zitadel/admin/admin.pat", cancellationToken);
        return _admin = new ZitadelAdmin(_http, Settings.Authority, token.Trim());
    }

    internal static Task<ProviderOutage> StopProvider(CancellationToken cancellationToken) =>
        ProviderOutage.Begin(token => ComposeStack.Stop("zitadel", token), StartProvider, cancellationToken);

    private static async Task StartProvider(CancellationToken cancellationToken)
    {
        await ComposeStack.Start("zitadel", cancellationToken);
        while (!await StackProbe.IsProviderReachable(_http, Settings.Authority, cancellationToken))
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
    }

    private static async Task<ExpiringPairing> StartPairing(ApiClient api, CancellationToken cancellationToken)
    {
        var pc = new SimulatedPc(api, _http);
        return new ExpiringPairing(pc, await pc.Start(cancellationToken));
    }

    private static void StartBrowserInstall()
    {
        var exitCode = Program.Main(["install", "chromium"]);
        if (exitCode != 0)
            throw new InvalidOperationException($"Playwright Chromium installation failed with exit code {exitCode}.");
    }
}
