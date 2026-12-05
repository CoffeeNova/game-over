using System.Globalization;

namespace GameOver.Shared.Theming.Emitters;

internal static class NumberFormat
{
    public static string Format(double value)
    {
        // Negative values that round to zero (-0.0004, -0.0) format as "-0".
        var text = value.ToString("0.###", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }
}
