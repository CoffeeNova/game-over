using System.Globalization;
using System.Resources;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using GameOver.BuildingBlocks.Contracts.Localization;

namespace GameOver.Notifications.Application.Email;

internal static partial class EmailRenderer
{
    private const string TemplateNamespace = "GameOver.Notifications.Application.Email.Templates";

    private static readonly ResourceManager _texts = new(
        $"{TemplateNamespace}.EmailText",
        typeof(EmailRenderer).Assembly
    );

    // Unicode ranges are widened so translated text is not turned into numeric entities; markup characters are still encoded.
    private static readonly HtmlEncoder _html = HtmlEncoder.Create(UnicodeRanges.All);

    private static readonly string _textLayout = LoadTemplate("layout.txt");
    private static readonly string _htmlLayout = LoadTemplate("layout.html");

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

    private static string VerificationHtml(string url, string button, string linkLine, string expiry)
    {
        var href = _html.Encode(url);
        return $"""
            <p style="margin:0 0 24px;"><a href="{href}" style="display:inline-block;padding:12px 24px;background:#2563eb;color:#ffffff;text-decoration:none;border-radius:6px;font-weight:bold;">{_html.Encode(
                button
            )}</a></p>
            <p style="margin:0 0 16px;">{_html.Encode(
                linkLine
            )}<br><a href="{href}" style="color:#2563eb;word-break:break-all;">{href}</a></p>
            <p style="margin:0 0 16px;">{_html.Encode(expiry)}</p>
            """;
    }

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
            ["subject"] = _html.Encode(parts.Subject),
            ["greeting"] = _html.Encode(parts.Greeting),
            ["intro"] = _html.Encode(parts.Intro),
            ["body"] = parts.HtmlBody,
            ["ignore"] = _html.Encode(parts.Ignore),
            ["signoff"] = _html.Encode(parts.SignOff),
        };

    // One pass over the layout: substituted values are never scanned again, so a value that contains {name} stays literal.
    internal static string Fill(string layout, Dictionary<string, string> slots) =>
        Slot().Replace(layout, match => slots[match.Groups["name"].Value]);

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
