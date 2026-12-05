using System.Collections.Frozen;

namespace GameOver.Shared.Theming.Tokens;

/// <summary>
/// CSS generic font families a font family token may end with. Only the web uses them; Avalonia ignores them.
/// </summary>
internal static class GenericFontFamilies
{
    public const string SansSerif = "sans-serif";
    public const string Serif = "serif";
    public const string Monospace = "monospace";
    public const string SystemUi = "system-ui";

    public static FrozenSet<string> All { get; } =
        FrozenSet.Create(StringComparer.Ordinal, SansSerif, Serif, Monospace, SystemUi);
}
