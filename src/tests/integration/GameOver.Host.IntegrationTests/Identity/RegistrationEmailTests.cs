using System.Net;
using GameOver.Identity.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class RegistrationEmailTests
{
    private const string Email = "parent@example.com";
    private const string Password = "abcdefgh1";
    private const string BaseUrlSetting = "Identity:EmailVerification:PublicBaseUrl";
    private const string BaseUrlVariable = "Identity__EmailVerification__PublicBaseUrl";

    private RegistrationDatabase _database = null!;
    private EmailVerificationTestHost _host = null!;

    [SetUp]
    public async Task SetUp()
    {
        _database = await RegistrationDatabase.Create();
        _host = EmailVerificationTestHost.Create(_database);
    }

    [TearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task Register_SendsVerificationEmailInRequestedLocale()
    {
        // Act
        using var response = await _host.Register(" Parent@Example.com ", Password, locale: "pt");

        // Assert
        var email = _host.Emails.Verifications.ShouldHaveSingleItem();
        email.To.ShouldBe(Email);
        email.Locale.Tag.ShouldBe("pt-BR");
        email.Link.AbsoluteUri.ShouldStartWith("http://localhost/verify-email?token=");
        var pendingRegistrations = await _database.ListPendingRegistrations();
        pendingRegistrations.ShouldHaveSingleItem().Locale.ShouldBe("pt-BR");
    }

    [Test]
    public async Task Register_UsesAcceptLanguage_WhenLocaleIsMissing()
    {
        // Act
        using var response = await _host.Register(Email, Password, acceptLanguage: "fr-CA");

        // Assert
        _host.Emails.Verifications.ShouldHaveSingleItem().Locale.Tag.ShouldBe("fr-FR");
    }

    [Test]
    public async Task Register_FallsBackToEnglish_WhenLocaleIsHostile()
    {
        // Act
        using var response = await _host.Register(Email, Password, locale: "../en-US", acceptLanguage: "zh-TW");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        _host.Emails.Verifications.ShouldHaveSingleItem().Locale.Tag.ShouldBe("en-US");
        var pendingRegistrations = await _database.ListPendingRegistrations();
        pendingRegistrations.ShouldHaveSingleItem().Locale.ShouldBe("en-US");
    }

    [Test]
    public async Task Register_SendsNoticeAndKeepsAccount_WhenAccountIsVerified()
    {
        // Arrange
        using var first = await _host.Register(Email, Password);
        var pendingRegistrations = await _database.ListPendingRegistrations();
        var passwordHash = pendingRegistrations.Single().PasswordHash;
        await _host.Activate(await _host.UserId(Email), passwordHash, "it-IT");

        // Act
        using var response = await _host.Register(Email, "another-pass-9", locale: "fr");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var notice = _host.Emails.Notices.ShouldHaveSingleItem();
        (notice.To, notice.Locale.Tag).ShouldBe((Email, "it-IT"));
        _host.Emails.Verifications.Count.ShouldBe(1);
        var pendingCount = await _database.CountPendingRegistrations();
        pendingCount.ShouldBe(1);
        var storedHash = await StoredPasswordHash();
        storedHash.ShouldBe(passwordHash);
    }

    [Test]
    public async Task Register_SendsFourthEmailOnlyAfterWindow()
    {
        // Arrange
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var registration = await _host.Register(Email, Password);
        }

        // Act
        using var blocked = await _host.Register(Email, Password);
        var sentWhileBlocked = _host.Emails.Verifications.Count;
        _host.Time.Advance(TimeSpan.FromMinutes(10));
        using var allowed = await _host.Register(Email, Password);

        // Assert
        blocked.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        sentWhileBlocked.ShouldBe(3);
        allowed.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        _host.Emails.Verifications.Count.ShouldBe(4);
        var pendingCount = await _database.CountPendingRegistrations();
        pendingCount.ShouldBe(4);
        var sentCount = await _database.CountSentEmails();
        sentCount.ShouldBe(4);
    }

    [Test]
    public async Task Register_CountsAccountExistsNoticeTowardsLimit()
    {
        // Arrange
        using var first = await _host.Register(Email, Password);
        var pendingRegistrations = await _database.ListPendingRegistrations();
        var hash = pendingRegistrations.Single().PasswordHash;
        await _host.Activate(await _host.UserId(Email), hash, "en-US");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var registration = await _host.Register(Email, Password);
        }

        // Assert
        _host.Emails.Notices.Count.ShouldBe(2);
        var sentCount = await _database.CountSentEmails();
        sentCount.ShouldBe(3);
    }

    [Test]
    public async Task Register_NeverExceedsLimit_WhenConcurrent()
    {
        // Arrange
        var body = new { email = Email, password = Password };

        // Act
        var statuses = await _database.RaceRegistrations(_host.Client, body, 10);

        // Assert
        statuses.ShouldAllBe(status => status == HttpStatusCode.Accepted);
        var userCount = await _database.CountUsers();
        userCount.ShouldBe(1);
        var pendingCount = await _database.CountPendingRegistrations();
        pendingCount.ShouldBe(3);
        _host.Emails.Verifications.Count.ShouldBe(3);
    }

    [Test]
    public async Task Register_NeverExceedsLimit_WhenConcurrentOnExistingAccount()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        var body = new { email = Email, password = Password };

        // Act
        var statuses = await _database.RaceRegistrations(_host.Client, body, 10, RegistrationDatabase.SentEmailsTable);

        // Assert
        statuses.ShouldAllBe(status => status == HttpStatusCode.Accepted);
        var sentCount = await _database.CountSentEmails();
        sentCount.ShouldBe(3);
        _host.Emails.Verifications.Count.ShouldBe(3);
    }

    [Test]
    public async Task Register_StoresNothing_WhenGlobalCapReached()
    {
        // Arrange
        await using var host = EmailVerificationTestHost.Create(
            _database,
            new Dictionary<string, string?> { ["Identity:EmailVerification:GlobalHourlyCap"] = "2" }
        );
        using var firstRegistration = await host.Register("one@example.com", Password);
        using var secondRegistration = await host.Register("two@example.com", Password);

        // Act
        using var response = await host.Register("three@example.com", Password);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var userCount = await _database.CountUsers();
        userCount.ShouldBe(2);
        var sentCount = await _database.CountSentEmails();
        sentCount.ShouldBe(2);
        host.Emails.Verifications.Count.ShouldBe(2);
    }

    [Test]
    public async Task Register_AddsNoPendingRegistration_WhenConfirmRacesRegistration()
    {
        // Arrange
        await using var host = EmailVerificationTestHost.Create(
            _database,
            new Dictionary<string, string?> { ["Identity:EmailVerification:GlobalHourlyCap"] = "1000" }
        );

        // Act
        for (var index = 0; index < 20; index++)
            await RaceConfirmWithRegistration(host, $"race{index}@example.com");

        // Assert
        var pendingCount = await _database.CountPendingRegistrationsOfVerifiedAccounts();
        pendingCount.ShouldBe(0);
    }

    [TestCase("/x", "Testing")]
    [TestCase("https://x.test/app", "Testing")]
    [TestCase("https://x.test/app/", "Production")]
    [TestCase("http://x.test", "Production")]
    [TestCase("https://x.test/?a=1", "Testing")]
    [TestCase("https://x.test/#f", "Testing")]
    [TestCase("https://user:pw@x.test", "Testing")]
    [TestCase("", "Testing")]
    public async Task Startup_Fails_WhenPublicBaseUrlIsInvalid(string value, string environmentName)
    {
        // Arrange
        var settings = new Dictionary<string, string?> { [BaseUrlSetting] = value };
        await using var factory = new GameOverFactory(
            _database.ConnectionString,
            settings: settings,
            environmentName: environmentName
        );

        // Act
        Func<HttpClient> start = factory.CreateClient;

        // Assert
        start.ShouldThrow<OptionsValidationException>().Message.ShouldContain(BaseUrlVariable);
    }

    [TestCase("GlobalDailyCap", "-1")]
    [TestCase("PerAccountCap", "-1")]
    [TestCase("PerAccountWindow", "00:00:00")]
    public async Task Startup_Fails_WhenEmailLimitIsInvalid(string name, string value)
    {
        // Arrange
        var settings = new Dictionary<string, string?> { [$"Identity:EmailVerification:{name}"] = value };
        await using var factory = new GameOverFactory(_database.ConnectionString, settings: settings);

        // Act
        Func<HttpClient> start = factory.CreateClient;

        // Assert
        start.ShouldThrow<OptionsValidationException>().Message.ShouldContain($"Identity__EmailVerification__{name}");
    }

    [Test]
    public async Task Startup_Succeeds_WhenPublicBaseUrlIsHttpInTesting()
    {
        // Arrange
        var settings = new Dictionary<string, string?> { [BaseUrlSetting] = "http://x.test:8080/" };
        await using var factory = new GameOverFactory(_database.ConnectionString, settings: settings);

        // Act
        using var client = factory.CreateClient();

        // Assert
        factory
            .Services.GetRequiredService<
                IOptions<GameOver.Identity.Application.Verification.EmailVerificationOptions>
            >()
            .Value.PublicBaseUrl.AbsoluteUri.ShouldBe("http://x.test:8080/");
    }

    private static async Task RaceConfirmWithRegistration(EmailVerificationTestHost host, string email)
    {
        using var registration = await host.Register(email, Password);
        var token = QueryToken(host.Emails.Verifications[^1].Link);

        var confirm = ConfirmPage(host, token);
        var register = host.Register(email, Password);
        using var racedRegistration = await register;
        using var confirmation = await confirm;
    }

    private static async Task<HttpResponseMessage> ConfirmPage(EmailVerificationTestHost host, string token)
    {
        using var form = new FormUrlEncodedContent([new("token", token)]);
        return await host.Client.PostAsync("/verify-email", form);
    }

    private static string QueryToken(Uri link) => Uri.UnescapeDataString(link.Query["?token=".Length..]);

    private async Task<string> StoredPasswordHash()
    {
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ParentUser>>();
        var user = await users.FindByEmailAsync(Email);
        return user!.PasswordHash!;
    }
}
