namespace GameOver.Identity.Application.Verification;

internal static class VerificationLink
{
    private const string Path = "verify-email";

    public static Uri For(Uri publicBaseUrl, string token)
    {
        var baseUrl = publicBaseUrl.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return new Uri($"{baseUrl}/{Path}?token={Uri.EscapeDataString(token)}");
    }
}
