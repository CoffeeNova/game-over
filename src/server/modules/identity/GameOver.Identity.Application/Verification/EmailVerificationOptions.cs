namespace GameOver.Identity.Application.Verification;

public sealed class EmailVerificationOptions
{
    public const string SectionName = "Identity:EmailVerification";

    // Validated at startup. Links in emails are built from it, never from the request's Host header.
    public required Uri PublicBaseUrl { get; set; }

    public int GlobalHourlyCap { get; set; } = 50;

    public int GlobalDailyCap { get; set; } = 200;
}
