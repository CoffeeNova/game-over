using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Themes;

internal static partial class HexColor
{
    public const string Formats = "'#RRGGBB' or '#RRGGBBAA'";

    public static ColorValue? Parse(JsonElement element) =>
        element.ValueKind == JsonValueKind.String ? Parse(element.GetString()!) : null;

    private static ColorValue? Parse(string text)
    {
        if (!Pattern().IsMatch(text))
            return null;

        var hex = text.AsSpan(1);
        var alpha = hex.Length == 8 ? ParseByte(hex[6..8]) : byte.MaxValue;
        return new ColorValue(ParseByte(hex[..2]), ParseByte(hex[2..4]), ParseByte(hex[4..6]), alpha);
    }

    private static byte ParseByte(ReadOnlySpan<char> hex) =>
        byte.Parse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

    // \z, not $: in .NET, $ also matches before a final newline.
    [GeneratedRegex(@"^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
