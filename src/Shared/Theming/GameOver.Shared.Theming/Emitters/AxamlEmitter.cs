using System.Globalization;
using System.Security;
using System.Text;
using GameOver.Shared.Theming.Themes;
using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Emitters;

/// <summary>
/// Writes a theme as an Avalonia resource dictionary. Colors become a <c>Color</c> and a <c>SolidColorBrush</c>
/// (<c>&lt;Key&gt;Brush</c>); dimensions an <c>x:Double</c> and a uniform <c>Thickness</c> (<c>&lt;Key&gt;Thickness</c>).
/// </summary>
internal static class AxamlEmitter
{
    public static string Emit(Theme theme)
    {
        var builder = new StringBuilder();
        builder.Append(
            "<ResourceDictionary xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">\n"
        );
        builder.Append(
            CultureInfo.InvariantCulture,
            $"  <!-- Generated from themes/{theme.Id}.json by GameOver.Shared.Theming. Do not edit. -->\n"
        );
        foreach (var token in theme.Tokens)
        {
            foreach (var line in Resources(token))
                builder.Append("  ").Append(line).Append('\n');
        }

        builder.Append("</ResourceDictionary>\n");
        return builder.ToString();
    }

    private static string[] Resources(ThemeToken token)
    {
        var key = token.Definition.ResourceKey;
        return token.Value switch
        {
            ColorValue color =>
            [
                $"<Color x:Key=\"{key}\">{Color(color)}</Color>",
                $"<SolidColorBrush x:Key=\"{key}Brush\" Color=\"{Color(color)}\" />",
            ],
            DimensionValue dimension when token.Definition.Type == TokenType.Radius =>
            [
                $"<CornerRadius x:Key=\"{key}\">{NumberFormat.Format(dimension.Pixels)}</CornerRadius>",
            ],
            DimensionValue dimension =>
            [
                $"<x:Double x:Key=\"{key}\">{NumberFormat.Format(dimension.Pixels)}</x:Double>",
                $"<Thickness x:Key=\"{key}Thickness\">{NumberFormat.Format(dimension.Pixels)}</Thickness>",
            ],
            FontFamilyValue family =>
            [
                $"<FontFamily x:Key=\"{key}\">{SecurityElement.Escape(string.Join(", ", family.Names))}</FontFamily>",
            ],
            FontWeightValue weight => [$"<FontWeight x:Key=\"{key}\">{WeightName(weight.Weight)}</FontWeight>"],
            ShadowValue shadow =>
            [
                $"<BoxShadows x:Key=\"{key}\">{NumberFormat.Format(shadow.X)} {NumberFormat.Format(shadow.Y)} "
                    + $"{NumberFormat.Format(shadow.Blur)} {NumberFormat.Format(shadow.Spread)} {Color(shadow.Color)}</BoxShadows>",
            ],
        };
    }

    // Avalonia color strings put alpha first: #AARRGGBB.
    private static string Color(ColorValue color) => $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    private static string WeightName(int weight) =>
        weight switch
        {
            100 => "Thin",
            200 => "ExtraLight",
            300 => "Light",
            400 => "Normal",
            500 => "Medium",
            600 => "SemiBold",
            700 => "Bold",
            800 => "ExtraBold",
            900 => "Black",
            _ => throw new ArgumentOutOfRangeException(
                nameof(weight),
                weight,
                "The loader accepts only 100 to 900 in steps of 100."
            ),
        };
}
