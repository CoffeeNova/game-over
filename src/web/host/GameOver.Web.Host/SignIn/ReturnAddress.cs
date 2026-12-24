using Microsoft.AspNetCore.Http.HttpResults;

namespace GameOver.Web.Host.SignIn;

internal static class ReturnAddress
{
    // Anything but a path of the panel becomes the root, so sign-in cannot send a parent to another site.
    public static string Normalize(string? value) => IsLocal(value) ? EncodeNonAscii(value!) : PanelPages.Root;

    // The framework also calls "~/x" local, which is not a path of the panel.
    private static bool IsLocal(string? value) => value is ['/', ..] && RedirectHttpResult.IsLocalUrl(value);

    // Kestrel refuses a Location header with other characters.
    private static string EncodeNonAscii(string value) =>
        string.Concat(
            value
                .EnumerateRunes()
                .Select(rune => rune.IsAscii ? rune.ToString() : Uri.EscapeDataString(rune.ToString()))
        );
}
