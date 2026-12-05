using System.Globalization;
using System.Text;
using GameOver.Shared.Theming.Themes;
using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Emitters;

/// <summary>Writes a theme as CSS custom properties scoped to <c>[data-theme="&lt;id&gt;"]</c>.</summary>
internal static class CssEmitter
{
    public static string Emit(Theme theme)
    {
        var builder = new StringBuilder();
        builder.Append(
            CultureInfo.InvariantCulture,
            $"/* Generated from themes/{theme.Id}.json by GameOver.Shared.Theming. Do not edit. */\n"
        );
        builder.Append(CultureInfo.InvariantCulture, $"[data-theme=\"{theme.Id}\"] {{\n");
        foreach (var token in theme.Tokens)
            builder.Append(CultureInfo.InvariantCulture, $"    {token.Definition.CssName}: {Value(token.Value)};\n");

        builder.Append("}\n");
        return builder.ToString();
    }

    private static string Value(TokenValue value) =>
        value switch
        {
            ColorValue color => Color(color),
            DimensionValue dimension => Pixels(dimension.Pixels),
            FontFamilyValue family => FontFamily(family),
            FontWeightValue weight => weight.Weight.ToString(CultureInfo.InvariantCulture),
            ShadowValue shadow =>
                $"{Pixels(shadow.X)} {Pixels(shadow.Y)} {Pixels(shadow.Blur)} {Pixels(shadow.Spread)} {Color(shadow.Color)}",
        };

    private static string Color(ColorValue color) =>
        color.A == 255
            ? $"#{color.R:X2}{color.G:X2}{color.B:X2}"
            : $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}";

    private static string Pixels(double value) => NumberFormat.Format(value) + "px";

    private static string FontFamily(FontFamilyValue family)
    {
        IEnumerable<string> entries = family.Names.Select(name => $"\"{name}\"");
        if (family.GenericFamily is not null)
            entries = entries.Append(family.GenericFamily);

        return string.Join(", ", entries);
    }
}
