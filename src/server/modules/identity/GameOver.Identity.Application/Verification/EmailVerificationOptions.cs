namespace GameOver.Identity.Application.Verification;

public sealed class EmailVerificationOptions
{
    public const string SectionName = "Identity:EmailVerification";

    // Validated at startup. Links in emails are built from it, never from the request's Host header.
    public required Uri PublicBaseUrl { get; set; }

    public int PerAccountCap { get; set; } = 3;

    public TimeSpan PerAccountWindow { get; set; } = TimeSpan.FromMinutes(10);

    public int GlobalHourlyCap { get; set; } = 50;

    public int GlobalDailyCap { get; set; } = 200;
}
