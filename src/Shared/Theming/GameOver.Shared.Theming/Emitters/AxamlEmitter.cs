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
        builder.Append(CultureInfo.InvariantCulture, $"  <!-- {GeneratedNotice.ForTheme(theme.Id)} -->\n");
        foreach (var line in theme.Tokens.SelectMany(token => Resources(token.Definition.ResourceKey, token.Value)))
            builder.Append("  ").Append(line).Append('\n');

        builder.Append("</ResourceDictionary>\n");
        return builder.ToString();
    }

    private static string[] Resources(string key, TokenValue value) =>
        value switch
        {
            ColorValue color =>
            [
                Resource("Color", key, Color(color)),
                $"<SolidColorBrush x:Key=\"{key}Brush\" Color=\"{Color(color)}\" />",
            ],
            DimensionValue dimension =>
            [
                Resource("x:Double", key, NumberFormat.Format(dimension.Pixels)),
                Resource("Thickness", $"{key}Thickness", NumberFormat.Format(dimension.Pixels)),
            ],
            RadiusValue radius => [Resource("CornerRadius", key, NumberFormat.Format(radius.Pixels))],
            FontFamilyValue family =>
            [
                Resource("FontFamily", key, SecurityElement.Escape(string.Join(", ", family.Names))),
            ],
            FontWeightValue weight => [Resource("FontWeight", key, WeightName(weight.Weight))],
            ShadowValue shadow => [Resource("BoxShadows", key, Shadow(shadow))],
        };

    private static string Resource(string element, string key, string content) =>
        $"<{element} x:Key=\"{key}\">{content}</{element}>";

    // Avalonia color strings put alpha first: #AARRGGBB.
    private static string Color(ColorValue color) => $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    private static string Shadow(ShadowValue shadow) =>
        $"{NumberFormat.Format(shadow.X)} {NumberFormat.Format(shadow.Y)} {NumberFormat.Format(shadow.Blur)} "
        + $"{NumberFormat.Format(shadow.Spread)} {Color(shadow.Color)}";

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
