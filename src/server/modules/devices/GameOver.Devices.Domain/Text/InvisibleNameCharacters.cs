using System.Globalization;
using System.Text;

namespace GameOver.Devices.Domain.Text;

internal static class InvisibleNameCharacters
{
    public static bool Contains(Rune rune) =>
        Rune.GetUnicodeCategory(rune)
            is UnicodeCategory.Control
                or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator
                or UnicodeCategory.ParagraphSeparator;
}
