using GameOver.BuildingBlocks.Contracts.Localization;

namespace GameOver.Identity.Application.Verification;

internal static class VerificationLink
{
    private const string Path = "verify-email";

    // The confirm page reads the locale to show the language of the email, not the browser's.
    public static Uri For(Uri publicBaseUrl, string token, Locale locale)
    {
        var baseUrl = publicBaseUrl.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return new Uri($"{baseUrl}/{Path}?token={Uri.EscapeDataString(token)}&locale={locale.Tag}");
    }
}
