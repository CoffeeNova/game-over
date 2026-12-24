using System.Globalization;
using System.Net;
using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Notifications.Application.Email;

namespace GameOver.Notifications.UnitTests.Email;

internal sealed class EmailRendererTests
{
    private static readonly Uri _link = new("https://example.test/verify-email?token=abc");

    private static IEnumerable<TestCaseData> KindsAndLocales =>
        Enum.GetValues<EmailKind>()
            .SelectMany(kind =>
                Locale.All.Select(locale => new TestCaseData(kind, locale).SetArgDisplayNames($"{kind}", locale.Tag))
            );

    private static IEnumerable<TestCaseData> Kinds =>
        Enum.GetValues<EmailKind>().Select(kind => new TestCaseData(kind));

    [TestCaseSource(nameof(KindsAndLocales))]
    public void Render_ProducesSubjectAndBothBodies_ForEveryKindAndLocale(EmailKind kind, Locale locale)
    {
        // Act
        var email = EmailRenderer.Render(kind, locale, _link);

        // Assert
        email.Subject.ShouldNotBeNullOrWhiteSpace();
        email.Subject.ShouldNotContain("\n");
        email.Subject.ShouldNotContain("\r");
        email.TextBody.ShouldNotContain("{");
        email.HtmlBody.ShouldNotContain("{");
    }

    [TestCaseSource(nameof(KindsAndLocales))]
    public void Render_BuildsPageFromTables_ForEveryKindAndLocale(EmailKind kind, Locale locale)
    {
        // Act
        var email = EmailRenderer.Render(kind, locale, _link);

        // Assert
        email.HtmlBody.ShouldContain("""<body style="margin:0;">""");
        email.HtmlBody.ShouldContain(
            """<table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" bgcolor="#f4f4f5">"""
        );
        email.HtmlBody.ShouldContain(
            """<td width="432" align="left" style="padding:24px;font-family:Arial,Helvetica,sans-serif;font-size:16px;line-height:1.5;color:#18181b;">"""
        );
        email.HtmlBody.ShouldNotContain("<div");
    }

    [TestCaseSource(nameof(KindsAndLocales))]
    public void Render_UsesNoPoorlySupportedCss_ForEveryKindAndLocale(EmailKind kind, Locale locale)
    {
        // Act
        var email = EmailRenderer.Render(kind, locale, _link);

        // Assert
        email.HtmlBody.ShouldNotContain("max-width");
        email.HtmlBody.ShouldNotContain("word-break");
        email.HtmlBody.ShouldNotContain("display:inline-block");
        email.HtmlBody.ShouldNotContain("<style");
    }

    [Test]
    public void Render_PutsLinkInHrefAndText_WhenVerification()
    {
        // Arrange
        var link = new Uri("https://example.test/verify-email?token=a&b");

        // Act
        var email = EmailRenderer.Render(EmailKind.Verification, Locale.Default, link);

        // Assert
        email.HtmlBody.ShouldContain("href=\"https://example.test/verify-email?token=a&amp;b\"");
        email.TextBody.ShouldContain("https://example.test/verify-email?token=a&b");
    }

    [Test]
    public void Render_ShowsLinkAsPlainTextInHtml_WhenVerification()
    {
        // Act
        var email = EmailRenderer.Render(EmailKind.Verification, Locale.Default, _link);

        // Assert
        email
            .HtmlBody.Replace("<wbr>", string.Empty)
            .ShouldContain(">https://example.test/verify-email?token=abc</a>");
    }

    [Test]
    public void Render_PutsButtonInTableCell_WhenVerification()
    {
        // Act
        var email = EmailRenderer.Render(EmailKind.Verification, Locale.Default, _link);

        // Assert
        email.HtmlBody.ShouldContain(
            """<td bgcolor="#2563eb" style="padding:12px 24px;border-radius:6px;font-family:Arial,Helvetica,sans-serif;font-size:16px;line-height:1.5;color:#18181b;"><a href="https://example.test/verify-email?token=abc" style="color:#ffffff;text-decoration:none;font-weight:bold;">Confirm email</a></td>"""
        );
    }

    [Test]
    public void Render_KeepsVisibleLinkInFixedTable_WhenVerification()
    {
        // Act
        var email = EmailRenderer.Render(EmailKind.Verification, Locale.Default, _link);

        // Assert
        email.HtmlBody.ShouldContain("""width="100%" style="table-layout:fixed;">""");
        email.HtmlBody.ShouldContain("""<td style="word-wrap:break-word;font-family:Arial""");
    }

    [Test]
    public void Render_BreaksVisibleLinkWithoutChangingIt_WhenVerification([Range(0, 9)] int padding)
    {
        // Arrange
        var link = new Uri(
            $"https://example.test/verify-email?a={new string('x', padding)}&token={new string('t', 43)}"
        );

        // Act
        var email = EmailRenderer.Render(EmailKind.Verification, Locale.Default, link);

        // Assert
        var pieces = VisibleLink(email.HtmlBody).Split("<wbr>").Select(WebUtility.HtmlDecode).ToList();
        pieces.ShouldAllBe(piece => piece!.Length <= 10);
        string.Concat(pieces).ShouldBe(link.AbsoluteUri);
        email.HtmlBody.Split($"href=\"{WebUtility.HtmlEncode(link.AbsoluteUri)}\"").Length.ShouldBe(3);
    }

    [Test]
    public void Render_DoesNotExpandPlaceholderInsideValue()
    {
        // Arrange
        var link = new Uri("https://example.test/verify-email?token={link}");

        // Act
        var email = EmailRenderer.Render(EmailKind.Verification, Locale.Default, link);

        // Assert
        email.TextBody.Split(link.AbsoluteUri).Length.ShouldBe(2);
        email.HtmlBody.Replace("<wbr>", string.Empty).Split(link.AbsoluteUri).Length.ShouldBe(4);
    }

    [Test]
    public void Fill_KeepsPlaceholderLiteral_WhenValueContainsIt()
    {
        // Arrange
        var slots = new Dictionary<string, string> { ["a"] = "{b}", ["b"] = "expanded" };

        // Act
        var result = EmailRenderer.Fill("{a} and {b}", slots);

        // Assert
        result.ShouldBe("{b} and expanded");
    }

    [Test]
    public void Render_UsesLocaleText()
    {
        // Arrange
        var russian = Locale.Match("ru-RU").ShouldNotBeNull();

        // Act
        var english = EmailRenderer.Render(EmailKind.Verification, Locale.Default, _link);
        var translated = EmailRenderer.Render(EmailKind.Verification, russian, _link);

        // Assert
        translated.Subject.ShouldNotBe(english.Subject);
    }

    [TestCaseSource(nameof(Kinds))]
    public void Render_ResolvesOwnText_ForEveryLocale(EmailKind kind)
    {
        // Act
        var emails = Locale.All.Select(locale => EmailRenderer.Render(kind, locale, _link)).ToList();

        // Assert
        emails.Select(email => email.Subject).Distinct().Count().ShouldBe(Locale.All.Count);
        emails.Select(email => email.TextBody).Distinct().Count().ShouldBe(Locale.All.Count);
    }

    [Test]
    public void Render_UsesNoAmbientCulture()
    {
        // Arrange
        var previous = CultureInfo.CurrentUICulture;
        RenderedEmail email;

        // Act
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
            email = EmailRenderer.Render(EmailKind.Verification, Locale.Default, _link);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        // Assert
        email.Subject.ShouldBe("Confirm your email for Game Over");
    }

    [Test]
    public void Render_HasNoLink_WhenAccountExists()
    {
        // Act
        var email = EmailRenderer.Render(EmailKind.AccountExists, Locale.Default, null);

        // Assert
        email.TextBody.ShouldNotContain("http");
        email.HtmlBody.ShouldNotContain("href");
        email.HtmlBody.ShouldNotContain("table-layout:fixed");
        email.HtmlBody.ShouldNotContain("#2563eb");
    }

    [Test]
    public void Render_Throws_WhenVerificationHasNoLink()
    {
        // Act
        var act = () => EmailRenderer.Render(EmailKind.Verification, Locale.Default, null);

        // Assert
        act.ShouldThrow<ArgumentNullException>();
    }

    [Test]
    public void Render_EncodesHtmlInText_ButNotInPlainText()
    {
        // Act
        var email = EmailRenderer.Render(EmailKind.AccountExists, Locale.Default, null);

        // Assert
        email.TextBody.ShouldContain("If it wasn't you");
        email.HtmlBody.ShouldContain("If it wasn&#x27;t you");
    }

    private static string VisibleLink(string html)
    {
        const string LinkStart = "style=\"color:#2563eb;\">";
        var start = html.IndexOf(LinkStart, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0);
        start += LinkStart.Length;
        return html[start..html.IndexOf("</a>", start, StringComparison.Ordinal)];
    }
}
