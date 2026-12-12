namespace GameOver.Identity.Api.Pages;

// Only these routes get the page security headers and culture (ADR-0023).
internal static class IdentityPages
{
    public static IReadOnlyList<string> Routes { get; } = [];
}
