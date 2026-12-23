namespace GameOver.Web.Host.SignIn;

internal static class ReturnAddress
{
    // Anything but a path of the panel becomes the root, so sign-in cannot send a parent to another site.
    public static string Normalize(string? value) => IsLocal(value) ? EncodeNonAscii(value!) : PanelPages.Root;

    // Browsers drop tabs and line feeds and read a backslash as a slash, so "/\t/host" and "/\host" leave the site.
    private static bool IsLocal(string? value) =>
        value is ['/', ..] and not ['/', '/' or '\\', ..] && !value.Any(char.IsControl);

    // Kestrel refuses a Location header with other characters.
    private static string EncodeNonAscii(string value) =>
        string.Concat(
            value
                .EnumerateRunes()
                .Select(rune => rune.IsAscii ? rune.ToString() : Uri.EscapeDataString(rune.ToString()))
        );
}
