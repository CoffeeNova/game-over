using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;

namespace GameOver.Host.IntegrationTests.Identity;

// What a browser does with the confirm page: open the link, then submit its form.
internal static partial class VerifyEmailRequests
{
    public const string Route = "/verify-email";
    public const string VerifiedText = "Your Game Over account is ready.";
    public const string InvalidText = "This link has expired or was already used. Sign up again to get a new link.";

    public static string TokenOf(Uri link) => QueryHelpers.ParseQuery(link.Query)["token"].ToString();

    public static string LocaleOf(Uri link) => QueryHelpers.ParseQuery(link.Query)["locale"].ToString();

    public static string LastToken(EmailVerificationTestHost host) => TokenOf(host.Emails.Verifications[^1].Link);

    public static async Task<HttpResponseMessage> Get(
        HttpClient client,
        string token,
        string? acceptLanguage = null,
        string? locale = null
    )
    {
        var url = WithLocale($"{Route}?token={Uri.EscapeDataString(token)}", '&', locale);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        AddAcceptLanguage(request, acceptLanguage);
        return await client.SendAsync(request);
    }

    public static async Task<HttpResponseMessage> Post(
        HttpClient client,
        string token,
        string? acceptLanguage = null,
        string? locale = null
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, WithLocale(Route, '?', locale));
        request.Content = new FormUrlEncodedContent([new("token", token)]);
        AddAcceptLanguage(request, acceptLanguage);
        return await client.SendAsync(request);
    }

    // The value of the form action, as the browser would post to it.
    public static string RenderedFormAction(string html) =>
        WebUtility.HtmlDecode(FormAction().Match(html).Groups["action"].Value);

    private static string WithLocale(string url, char separator, string? locale) =>
        locale is null ? url : $"{url}{separator}locale={Uri.EscapeDataString(locale)}";

    private static void AddAcceptLanguage(HttpRequestMessage request, string? acceptLanguage)
    {
        if (acceptLanguage is not null)
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);
    }

    public static async Task<bool> IsVerified(HttpResponseMessage response)
    {
        var body = await DecodedBody(response);
        return body.Contains(VerifiedText, StringComparison.Ordinal);
    }

    public static async Task<bool> IsInvalid(HttpResponseMessage response)
    {
        var body = await DecodedBody(response);
        return body.Contains(InvalidText, StringComparison.Ordinal);
    }

    // The renderer writes characters outside Basic Latin as references; a browser decodes them.
    private static async Task<string> DecodedBody(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    public static IReadOnlyList<string> StylesheetPaths(string html) =>
        [.. StylesheetLink().Matches(html).Select(match => match.Groups["href"].Value)];

    // The value of the hidden token input, as the browser would submit it.
    public static string RenderedToken(string html) =>
        WebUtility.HtmlDecode(HiddenTokenInput().Match(html).Groups["value"].Value);

    [GeneratedRegex("""<input type="hidden" name="token" value="(?<value>[^"]*)" """, RegexOptions.None, 1000)]
    private static partial Regex HiddenTokenInput();

    [GeneratedRegex("""<link[^>]*rel="stylesheet"[^>]*href="(?<href>[^"]+)"[^>]*>""", RegexOptions.None, 1000)]
    private static partial Regex StylesheetLink();

    [GeneratedRegex("""<form method="post" action="(?<action>[^"]*)">""", RegexOptions.None, 1000)]
    private static partial Regex FormAction();
}
