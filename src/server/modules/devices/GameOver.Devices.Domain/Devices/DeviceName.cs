using System.Buffers;
using System.Text;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Domain.Text;

namespace GameOver.Devices.Domain.Devices;

public static class DeviceName
{
    public static bool IsValid(string name)
    {
        if (name.Trim().Length is 0 or > Device.NameMaxLength)
            return false;

        var remaining = name.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) is not OperationStatus.Done)
                return false;

            if (InvisibleNameCharacters.Contains(rune))
                return false;

            remaining = remaining[consumed..];
        }

        return true;
    }

    public static ValidationError Invalid() =>
        new([
            $"The device name must have 1 to {Device.NameMaxLength} characters and no control, invisible formatting, or line separator characters.",
        ]);
}
