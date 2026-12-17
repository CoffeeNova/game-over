using GameOver.IdentityProvider.E2ETests.Login;
using GameOver.IdentityProvider.E2ETests.Mail;
using GameOver.IdentityProvider.E2ETests.Oidc;
using GameOver.IdentityProvider.E2ETests.Settings;
using Microsoft.Playwright;

[assembly: NonParallelizable]

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

[SetUpFixture]
internal sealed class E2EStack
{
    private static readonly HttpClient _http = new();
    private static readonly PasswordPacer _pacer = new(TimeProvider.System);
    private static E2ESettings? _settings;
    private static OidcClient? _oidc;
    private static Mailpit? _mail;
    private static IPlaywright? _playwright;
    private static IBrowser? _browser;

    internal static string? UnavailableReason { get; private set; }
    internal static HttpClient Http => _http;
    internal static PasswordPacer Pacer => _pacer;
    internal static E2ESettings Settings =>
        _settings ?? throw new InvalidOperationException("E2E stack is unavailable.");
    internal static OidcClient Oidc => _oidc ?? throw new InvalidOperationException("E2E stack is unavailable.");
    internal static Mailpit Mail => _mail ?? throw new InvalidOperationException("E2E stack is unavailable.");
    internal static IBrowser Browser => _browser ?? throw new InvalidOperationException("E2E stack is unavailable.");

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var configuration = E2ESettings.LoadConfiguration();
        UnavailableReason = await StackProbe.FindUnavailableReason(configuration, _http, cancellationToken);
        if (UnavailableReason is not null)
            return;
        _settings = E2ESettings.Read(configuration);
        _oidc = await OidcClient.Discover(_http, _settings, cancellationToken);
        _mail = new Mailpit(_http, _settings.MailpitBaseUrl);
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
        _http.Dispose();
    }

    private static void StartBrowserInstall()
    {
        var exitCode = Program.Main(["install", "chromium"]);
        if (exitCode != 0)
            throw new InvalidOperationException($"Playwright Chromium installation failed with exit code {exitCode}.");
    }
}
