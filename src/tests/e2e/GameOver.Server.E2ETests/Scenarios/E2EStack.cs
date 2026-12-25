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
    private const string Unavailable = "E2E stack is unavailable.";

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
    internal static E2ESettings Settings => Required(_settings);
    internal static OidcClient Oidc => Required(_oidc);
    internal static Mailpit Mail => Required(_mail);
    internal static ApiClient Api => Required(_api);
    internal static IBrowser Browser => Required(_browser);

    // Started with the run, so the real expiry of 10 minutes passes while other scenarios run. Never confirm it.
    internal static ExpiringPairing UnconfirmedPairing => Required(_unconfirmedPairing);

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var configuration = E2ESettings.LoadConfiguration();
        _unavailableReason = StackRequirement.FindMissingOptIn(
            Environment.GetEnvironmentVariable(StackRequirement.OptInVariable)
        ) ?? await StackProbe.FindUnavailableReason(configuration, _http, cancellationToken);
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

    // The bootstrap's token of the instance owner, read as zitadel-bootstrap.cs does. It passes through a temporary file that is deleted at once.
    internal static async Task<ZitadelAdmin> Admin(CancellationToken cancellationToken)
    {
        if (_admin is not null)
            return _admin;
        var token = await ComposeStack.ReadFile("zitadel", "/zitadel/admin/admin.pat", cancellationToken);
        return _admin = new ZitadelAdmin(_http, Settings.Authority, token.Trim(), Oidc);
    }

    internal static Task<ProviderOutage> StopProvider() =>
        ProviderOutage.Begin(token => ComposeStack.Stop("zitadel", token), StartProvider);

    private static T Required<T>(T? value)
        where T : class => value ?? throw new InvalidOperationException(Unavailable);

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
