using System.Net;
using System.Text.RegularExpressions;

namespace GameOver.Host.IntegrationTests.Identity;

// What a browser does with the confirm page: open the link, then submit its form.
internal static partial class VerifyEmailRequests
{
    public const string Route = "/verify-email";
    public const string VerifiedText = "Your Game Over account is ready.";
    public const string InvalidText = "This link has expired or was already used. Sign up again to get a new link.";

    public static string TokenOf(Uri link) => Uri.UnescapeDataString(link.Query["?token=".Length..]);

    public static string LastToken(EmailVerificationTestHost host) => TokenOf(host.Emails.Verifications[^1].Link);

    public static async Task<HttpResponseMessage> Get(HttpClient client, string token, string? acceptLanguage = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Route}?token={Uri.EscapeDataString(token)}");
        if (acceptLanguage is not null)
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);

        return await client.SendAsync(request);
    }

    public static async Task<HttpResponseMessage> Post(HttpClient client, string token, string? acceptLanguage = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route);
        request.Content = new FormUrlEncodedContent([new("token", token)]);
        if (acceptLanguage is not null)
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);

        return await client.SendAsync(request);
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
}
