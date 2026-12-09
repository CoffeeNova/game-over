using System.Net;
using GameOver.Identity.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static GameOver.Host.IntegrationTests.Identity.VerifyEmailRequests;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class VerifyEmailPageTests
{
    private const string Email = "parent@example.com";
    private const string Password = "abcdefgh1";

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
    public async Task Get_ShowsConfirmForm_AndDoesNotConsumeToken()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        var token = LastToken(_host);

        // Act
        using var first = await Get(_host.Client, token);
        using var second = await Get(_host.Client, token);
        using var post = await Post(_host.Client, token);

        // Assert
        foreach (var response in new[] { first, second })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var html = await response.Content.ReadAsStringAsync();
            html.ShouldContain("""<form method="post" action="/verify-email?locale=en-US">""");
            html.ShouldContain($"""<input type="hidden" name="token" value="{token}" />""");
        }

        var verified = await IsVerified(post);
        verified.ShouldBeTrue();
        var user = await _database.SingleUser();
        user.EmailConfirmed.ShouldBeTrue();
    }

    [Test]
    public async Task Get_ChangesNothing_WhenTokenIsUnknown()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);

        // Act
        using var response = await Get(_host.Client, "not-a-token");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var user = await _database.SingleUser();
        user.EmailConfirmed.ShouldBeFalse();
        var pendingCount = await _database.CountPendingRegistrations();
        pendingCount.ShouldBe(1);
    }

    [Test]
    public async Task Get_EncodesToken_WhenItHoldsMarkup()
    {
        // Arrange
        const string Hostile = "\"><script>alert(1)</script>";

        // Act
        using var response = await Get(_host.Client, Hostile);

        // Assert
        var html = await response.Content.ReadAsStringAsync();
        html.ShouldNotContain("<script");
        html.ShouldNotContain(Hostile);
    }

    [Test]
    public async Task Post_VerifiesAccountWithRegistrationPasswordAndLocale()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password, locale: "fr");

        // Act
        using var response = await Post(_host.Client, LastToken(_host));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var verified = await IsVerified(response);
        verified.ShouldBeTrue("the page follows the browser language, which is not set here");
        var user = await FindUser();
        user.EmailConfirmed.ShouldBeTrue();
        user.Locale.ShouldBe("fr-FR");
        var passwordMatches = await CheckPassword(Password);
        passwordMatches.ShouldBeTrue();
        var pendingCount = await _database.CountPendingRegistrations();
        pendingCount.ShouldBe(0);
    }

    [Test]
    public async Task Post_ActivatesOwnPassword_WhenStrangerRegisteredBeforeAndAfter()
    {
        // Arrange
        using var strangerFirstRegistration = await _host.Register(Email, "stranger-pass-1");
        var strangerFirst = LastToken(_host);
        using var ownerRegistration = await _host.Register(Email, "owner-pass-22");
        var owner = LastToken(_host);
        using var strangerLastRegistration = await _host.Register(Email, "stranger-pass-3");
        var strangerLast = LastToken(_host);

        // Act
        using var confirmed = await Post(_host.Client, owner);
        using var first = await Post(_host.Client, strangerFirst);
        using var last = await Post(_host.Client, strangerLast);

        // Assert
        var verified = await IsVerified(confirmed);
        verified.ShouldBeTrue();
        var firstInvalid = await IsInvalid(first);
        firstInvalid.ShouldBeTrue();
        var lastInvalid = await IsInvalid(last);
        lastInvalid.ShouldBeTrue();
        var ownerPasswordMatches = await CheckPassword("owner-pass-22");
        ownerPasswordMatches.ShouldBeTrue();
        var strangerFirstPasswordMatches = await CheckPassword("stranger-pass-1");
        strangerFirstPasswordMatches.ShouldBeFalse();
        var strangerLastPasswordMatches = await CheckPassword("stranger-pass-3");
        strangerLastPasswordMatches.ShouldBeFalse();
    }

    [Test]
    public async Task Post_ShowsInvalid_WhenReused()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        var token = LastToken(_host);
        using var confirmation = await Post(_host.Client, token);

        // Act
        using var response = await Post(_host.Client, token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var invalid = await IsInvalid(response);
        invalid.ShouldBeTrue();
    }

    [Test]
    public async Task Post_ShowsInvalid_WhenExpired()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        _host.Time.Advance(TimeSpan.FromHours(24));

        // Act
        using var response = await Post(_host.Client, LastToken(_host));

        // Assert
        var invalid = await IsInvalid(response);
        invalid.ShouldBeTrue();
        var user = await _database.SingleUser();
        user.EmailConfirmed.ShouldBeFalse();
        var parentUser = await FindUser();
        parentUser.PasswordHash.ShouldBeNull();
    }

    [Test]
    public async Task Post_Verifies_JustBeforeExpiry()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        _host.Time.Advance(TimeSpan.FromHours(24) - TimeSpan.FromSeconds(1));

        // Act
        using var response = await Post(_host.Client, LastToken(_host));

        // Assert
        var verified = await IsVerified(response);
        verified.ShouldBeTrue();
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("not-a-token")]
    [TestCase("../../etc/passwd")]
    public async Task Post_ShowsInvalidAndChangesNothing_WhenTokenIsNotValid(string token)
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);

        // Act
        using var response = await Post(_host.Client, token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var invalid = await IsInvalid(response);
        invalid.ShouldBeTrue();
        var user = await _database.SingleUser();
        user.EmailConfirmed.ShouldBeFalse();
        var pendingCount = await _database.CountPendingRegistrations();
        pendingCount.ShouldBe(1);
    }

    [Test]
    public async Task Post_ShowsInvalid_WhenTokenIsMissing()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        using var form = new FormUrlEncodedContent([new("other", LastToken(_host))]);

        // Act
        using var response = await _host.Client.PostAsync(Route, form);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var invalid = await IsInvalid(response);
        invalid.ShouldBeTrue();
        var user = await _database.SingleUser();
        user.EmailConfirmed.ShouldBeFalse();
    }

    [Test]
    public async Task Post_IsRejected_WhenFormIsEmpty()
    {
        // Arrange
        using var form = new FormUrlEncodedContent([]);

        // Act
        using var response = await _host.Client.PostAsync(Route, form);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Post_IsRejected_WhenBodyIsNotAForm()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        using var json = JsonContent.Create(new { token = LastToken(_host) });

        // Act
        using var response = await _host.Client.PostAsync(Route, json);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        var user = await _database.SingleUser();
        user.EmailConfirmed.ShouldBeFalse();
    }

    [Test]
    public async Task Post_Verifies_WithoutAntiforgeryToken()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        using var form = new FormUrlEncodedContent([new("token", LastToken(_host))]);

        // Act
        using var response = await _host.Client.PostAsync(Route, form);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var verified = await IsVerified(response);
        verified.ShouldBeTrue();
    }

    [Test]
    public async Task Confirm_Verifies_WhenTokenHasSurroundingWhitespace()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);

        // Act
        using var response = await Post(_host.Client, $"  {LastToken(_host)}\r\n");

        // Assert
        var verified = await IsVerified(response);
        verified.ShouldBeTrue();
    }

    [Test]
    public async Task Confirm_Verifies_WhenTokenIsPercentEncodedInQuery()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        var token = LastToken(_host);
        var encoded = string.Concat(token.Select(character => $"%{(int)character:X2}"));

        // Act
        using var page = await _host.Client.GetAsync($"{Route}?token={encoded}");
        var html = await page.Content.ReadAsStringAsync();
        var rendered = RenderedToken(html);
        using var response = await Post(_host.Client, rendered);

        // Assert
        rendered.ShouldBe(token);
        var verified = await IsVerified(response);
        verified.ShouldBeTrue();
        var user = await _database.SingleUser();
        user.EmailConfirmed.ShouldBeTrue();
    }

    [TestCase("GET", HttpStatusCode.OK)]
    [TestCase("POST", HttpStatusCode.OK)]
    [TestCase("POST_EMPTY_FORM", HttpStatusCode.BadRequest)]
    [TestCase("POST_JSON", HttpStatusCode.UnsupportedMediaType)]
    public async Task Page_SendsSecurityHeaders(string method, HttpStatusCode expectedStatus)
    {
        // Arrange
        using var registration = await _host.Register(Email, Password);
        var token = LastToken(_host);

        // Act
        using var response = await Send(method, token);

        // Assert
        response.StatusCode.ShouldBe(expectedStatus);
        Header(response, "Content-Security-Policy")
            .ShouldBe(
                "default-src 'none'; style-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'"
            );
        Header(response, "X-Content-Type-Options").ShouldBe("nosniff");
        Header(response, "Referrer-Policy").ShouldBe("no-referrer");
        Header(response, "Cache-Control").ShouldBe("no-store");
        if (expectedStatus == HttpStatusCode.OK)
            response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("text/html");
    }

    private async Task<HttpResponseMessage> Send(string method, string token)
    {
        switch (method)
        {
            case "GET":
                return await Get(_host.Client, token);
            case "POST":
                return await Post(_host.Client, token);
            case "POST_EMPTY_FORM":
                using (var form = new FormUrlEncodedContent([]))
                    return await _host.Client.PostAsync(Route, form);
            default:
                using (var json = JsonContent.Create(new { token }))
                    return await _host.Client.PostAsync(Route, json);
        }
    }

    [Test]
    public async Task Page_HasNoInlineStyleScriptOrExternalResource()
    {
        // Arrange
        var token = "abc";

        // Act
        using var get = await Get(_host.Client, token);
        using var post = await Post(_host.Client, token);

        // Assert
        foreach (var response in new[] { get, post })
        {
            var html = await response.Content.ReadAsStringAsync();
            html.ShouldNotContain("<script");
            html.ShouldNotContain("<style");
            html.ShouldNotContain("style=");
            html.ShouldNotContain("http://");
            html.ShouldNotContain("https://");
            StylesheetPaths(html).ShouldAllBe(path => path.StartsWith('/'));
        }
    }

    [Test]
    public async Task Page_BuildsNothingFromHostHeader()
    {
        // Arrange
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Route}?token=abc");
        request.Headers.Host = "evil.test";

        // Act
        using var response = await _host.Client.SendAsync(request);

        // Assert
        var html = await response.Content.ReadAsStringAsync();
        html.ShouldNotContain("evil.test");
    }

    [TestCase("ru", "ru-RU", "Да, подтвердить")]
    [TestCase("zh-CN,zh;q=0.9", "zh-Hans", "是的，验证邮箱")]
    [TestCase("fr-CA", "fr-FR", "Oui, confirmer")]
    [TestCase("zh-TW", "en-US", "Yes, confirm")]
    [TestCase("../en-US", "en-US", "Yes, confirm")]
    [TestCase(null, "en-US", "Yes, confirm")]
    public async Task Page_UsesAcceptLanguage(string? acceptLanguage, string expectedLanguage, string expectedButton)
    {
        // Act
        using var response = await Get(_host.Client, "abc", acceptLanguage);

        // Assert
        // The renderer writes anything outside Basic Latin as character references; a browser decodes them.
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        html.ShouldContain($"<html lang=\"{expectedLanguage}\"");
        html.ShouldContain($">{expectedButton}</button>");
    }

    [TestCase("ru-RU", "en", "ru-RU", "Да, подтвердить")]
    [TestCase("ru", "en", "ru-RU", "Да, подтвердить")]
    [TestCase("xx", "fr", "fr-FR", "Oui, confirmer")]
    [TestCase("../ru-RU", "it", "it-IT", "Sì, conferma")]
    [TestCase("", null, "en-US", "Yes, confirm")]
    public async Task Get_UsesLocaleFromQuery_BeforeAcceptLanguage(
        string locale,
        string? acceptLanguage,
        string expectedLanguage,
        string expectedButton
    )
    {
        // Act
        using var response = await Get(_host.Client, "abc", acceptLanguage, locale);

        // Assert
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        html.ShouldContain($"<html lang=\"{expectedLanguage}\"");
        html.ShouldContain($">{expectedButton}</button>");
        RenderedFormAction(html).ShouldBe($"/verify-email?locale={expectedLanguage}");
    }

    [Test]
    public async Task Post_UsesLocaleFromQuery_BeforeAcceptLanguage()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password, locale: "ru");

        // Act
        using var response = await Post(_host.Client, LastToken(_host), acceptLanguage: "en", locale: "ru-RU");

        // Assert
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        html.ShouldContain("<html lang=\"ru-RU\"");
        html.ShouldContain("Ваш аккаунт Game Over готов.");
        var user = await _database.SingleUser();
        user.EmailConfirmed.ShouldBeTrue();
    }

    [Test]
    public async Task Link_OpensPageInRegistrationLocale_WhenBrowserLanguageDiffers()
    {
        // Arrange
        using var registration = await _host.Register(Email, Password, locale: "ru");
        var link = _host.Emails.Verifications[^1].Link;
        using var request = new HttpRequestMessage(HttpMethod.Get, link.PathAndQuery);
        request.Headers.TryAddWithoutValidation("Accept-Language", "en");

        // Act
        using var response = await _host.Client.SendAsync(request);

        // Assert
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        html.ShouldContain("<html lang=\"ru-RU\"");
        RenderedFormAction(html).ShouldBe("/verify-email?locale=ru-RU");
    }

    [Test]
    public async Task Page_StylesheetIsServed()
    {
        // Arrange
        using var page = await Get(_host.Client, "abc");
        var paths = StylesheetPaths(await page.Content.ReadAsStringAsync());

        // Act
        var responses = new List<HttpResponseMessage>();
        foreach (var path in paths)
            responses.Add(await _host.Client.GetAsync(path));

        // Assert
        paths.ShouldContain("/themes/light.css");
        foreach (var response in responses)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("text/css");
            var css = await response.Content.ReadAsStringAsync();
            css.ShouldNotBeEmpty();
            response.Dispose();
        }
    }

    [Test]
    public async Task Page_ServedThemeDefinesItsVariables()
    {
        // Act
        var css = await _host.Client.GetStringAsync("/themes/light.css");

        // Assert
        css.ShouldContain("[data-theme=\"light\"]");
        css.ShouldContain("--color-accent");
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(", ", values) : null;

    private async Task<ParentUser> FindUser()
    {
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ParentUser>>();
        return (await users.FindByEmailAsync(Email))!;
    }

    private async Task<bool> CheckPassword(string password)
    {
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ParentUser>>();
        var user = (await users.FindByEmailAsync(Email))!;
        return await users.CheckPasswordAsync(user, password);
    }
}
