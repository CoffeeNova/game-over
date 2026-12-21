using System.Buffers;
using System.Globalization;
using System.Text;

namespace GameOver.Devices.Domain.Devices;

internal static class DeviceName
{
    internal static bool IsValid(string name)
    {
        if (name.Trim().Length is 0 or > Device.NameMaxLength)
            return false;

        var remaining = name.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) is not OperationStatus.Done)
                return false;

            if (IsInvisible(rune))
                return false;

            remaining = remaining[consumed..];
        }

        return true;
    }

    private static bool IsInvisible(Rune rune) =>
        Rune.GetUnicodeCategory(rune)
            is UnicodeCategory.Control
                or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator
                or UnicodeCategory.ParagraphSeparator;
}
