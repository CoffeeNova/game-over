using System.Globalization;
using System.Resources;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using GameOver.BuildingBlocks.Contracts.Localization;

namespace GameOver.Notifications.Application.Email;

internal static partial class EmailRenderer
{
    private static readonly ResourceManager _texts = new(
        $"{TemplateNamespace}.EmailText",
        typeof(EmailRenderer).Assembly
    );

    // Unicode ranges are widened so translated text is not turned into numeric entities; markup characters are still encoded.
    private static readonly HtmlEncoder _html = HtmlEncoder.Create(UnicodeRanges.All);

    private static readonly string _textLayout = LoadTemplate("layout.txt");
    private static readonly string _htmlLayout = LoadTemplate("layout.html");

    private const string TemplateNamespace = "GameOver.Notifications.Application.Email.Templates";
    private const string AccentColor = "#2563eb";
    private const string LayoutTableAttributes =
        "role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"";

    // Set on every text cell: some email clients do not pass font styles down into nested tables.
    private const string TextStyle =
        "font-family:Arial,Helvetica,sans-serif;font-size:16px;line-height:1.5;color:#18181b;";

    private const int UrlPieceLength = 10;

    public static RenderedEmail Render(EmailKind kind, Locale locale, Uri? link)
    {
        var culture = CultureInfo.GetCultureInfo(locale.Tag);
        var parts = kind switch
        {
            EmailKind.Verification => VerificationParts(culture, link ?? throw new ArgumentNullException(nameof(link))),
            EmailKind.AccountExists => AccountExistsParts(culture),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        return new RenderedEmail(
            parts.Subject,
            Fill(_textLayout, TextSlots(parts)),
            Fill(_htmlLayout, HtmlSlots(parts, locale))
        );
    }

    // One pass over the layout: substituted values are never scanned again, so a value that contains {name} stays literal.
    internal static string Fill(string layout, Dictionary<string, string> slots) =>
        Slot().Replace(layout, match => slots[match.Groups["name"].Value]);

    private static Parts VerificationParts(CultureInfo culture, Uri link)
    {
        var url = link.AbsoluteUri;
        var linkLine = Text(culture, "VerificationLinkLine");
        var button = Text(culture, "VerificationButton");
        var expiry = Text(culture, "VerificationExpiry");
        return new Parts(
            Subject: Text(culture, "VerificationSubject"),
            Greeting: Text(culture, "Greeting"),
            Intro: Text(culture, "VerificationIntro"),
            TextBody: $"{linkLine}\n{url}\n\n{expiry}",
            HtmlBody: VerificationHtml(url, button, linkLine, expiry),
            Ignore: Text(culture, "VerificationIgnore"),
            SignOff: Text(culture, "SignOff")
        );
    }

    private static string VerificationHtml(string url, string button, string linkLine, string expiry) => $"""
        {ButtonHtml(url, button)}
        <p style="margin:0;">{_html.Encode(linkLine)}</p>
        {LinkHtml(url)}
        <p style="margin:0 0 16px;">{_html.Encode(expiry)}</p>
        """;

    private static string ButtonHtml(string url, string text)
    {
        var href = _html.Encode(url);
        var label = _html.Encode(text);
        return $"""
            <table {LayoutTableAttributes}>
            <tr><td bgcolor="{AccentColor}" style="padding:12px 24px;border-radius:6px;{TextStyle}"><a href="{href}" style="color:#ffffff;text-decoration:none;font-weight:bold;">{label}</a></td></tr>
            <tr><td height="24"></td></tr>
            </table>
            """;
    }

    // Some clients drop <wbr>. Without table-layout:fixed a long URL would then stretch the card past a phone screen.
    private static string LinkHtml(string url)
    {
        var href = _html.Encode(url);
        var visibleUrl = BreakableHtml(url);
        return $"""
            <table {LayoutTableAttributes} width="100%" style="table-layout:fixed;">
            <tr><td style="word-wrap:break-word;{TextStyle}"><a href="{href}" style="color:{AccentColor};">{visibleUrl}</a></td></tr>
            <tr><td height="16"></td></tr>
            </table>
            """;
    }

    // Encoded after the split, so that no break lands inside an entity such as &amp;.
    private static string BreakableHtml(string url) =>
        string.Join("<wbr>", url.Chunk(UrlPieceLength).Select(piece => _html.Encode(new string(piece))));

    private static Parts AccountExistsParts(CultureInfo culture)
    {
        var action = Text(culture, "AccountExistsAction");
        return new Parts(
            Subject: Text(culture, "AccountExistsSubject"),
            Greeting: Text(culture, "Greeting"),
            Intro: Text(culture, "AccountExistsIntro"),
            TextBody: action,
            HtmlBody: $"""<p style="margin:0 0 16px;">{_html.Encode(action)}</p>""",
            Ignore: Text(culture, "AccountExistsIgnore"),
            SignOff: Text(culture, "SignOff")
        );
    }

    private static Dictionary<string, string> TextSlots(Parts parts) =>
        new()
        {
            ["greeting"] = parts.Greeting,
            ["intro"] = parts.Intro,
            ["body"] = parts.TextBody,
            ["ignore"] = parts.Ignore,
            ["signoff"] = parts.SignOff,
        };

    private static Dictionary<string, string> HtmlSlots(Parts parts, Locale locale) =>
        new()
        {
            ["lang"] = _html.Encode(locale.Tag),
            ["tableattributes"] = LayoutTableAttributes,
            ["textstyle"] = TextStyle,
            ["subject"] = _html.Encode(parts.Subject),
            ["greeting"] = _html.Encode(parts.Greeting),
            ["intro"] = _html.Encode(parts.Intro),
            ["body"] = parts.HtmlBody,
            ["ignore"] = _html.Encode(parts.Ignore),
            ["signoff"] = _html.Encode(parts.SignOff),
        };

    private static string Text(CultureInfo culture, string key) =>
        _texts.GetString(key, culture) ?? throw new InvalidOperationException($"Email text '{key}' is missing.");

    private static string LoadTemplate(string name)
    {
        using var stream = typeof(EmailRenderer).Assembly.GetManifestResourceStream($"{TemplateNamespace}.{name}")
            ?? throw new InvalidOperationException($"Email template '{name}' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"\{(?<name>[a-z]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Slot();

    private sealed record Parts(
        string Subject,
        string Greeting,
        string Intro,
        string TextBody,
        string HtmlBody,
        string Ignore,
        string SignOff
    )
    {
        public override string ToString() => nameof(Parts);
    }
}
