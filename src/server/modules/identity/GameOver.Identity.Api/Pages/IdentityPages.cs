namespace GameOver.Identity.Api.Pages;

// Routes of the HTML pages the API renders (ADR-0023). Only these get the page security headers and culture.
// None exist while parents sign in with the external provider (ADR-0024); the layout, localization, and headers stay
// for the next page.
internal static class IdentityPages
{
    public static IReadOnlyList<string> Routes { get; } = [];
}
