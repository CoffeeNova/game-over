namespace GameOver.Identity.Application.Verification;

public sealed class EmailVerificationOptions
{
    public const string SectionName = "Identity:EmailVerification";

    // Validated at startup. Links in emails are built from it, never from the request's Host header.
    public Uri PublicBaseUrl { get; set; } = null!;

    public int GlobalHourlyCap { get; set; } = 50;

    public int GlobalDailyCap { get; set; } = 200;
}
