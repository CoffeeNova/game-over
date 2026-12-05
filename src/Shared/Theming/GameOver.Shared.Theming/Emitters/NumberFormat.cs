using System.Globalization;

namespace GameOver.Shared.Theming.Emitters;

internal static class NumberFormat
{
    /// <summary>Culture-independent number with up to three decimals; never "-0".</summary>
    public static string Format(double value) =>
        value == 0 ? "0" : value.ToString("0.###", CultureInfo.InvariantCulture);
}
