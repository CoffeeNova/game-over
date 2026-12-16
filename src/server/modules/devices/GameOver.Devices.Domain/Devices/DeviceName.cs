namespace GameOver.Devices.Domain.Devices;

internal static class DeviceName
{
    internal static bool IsValid(string name)
    {
        if (name.Trim().Length is 0 or > Device.NameMaxLength)
            return false;

        return !name.Any(character =>
            char.IsControl(character)
            || character
                is '\u061C'
                    or '\u200E'
                    or '\u200F'
                    or >= '\u202A'
                    and <= '\u202E'
                    or >= '\u2066'
                    and <= '\u2069'
        );
    }
}
