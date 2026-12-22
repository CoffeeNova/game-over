using System.Globalization;
using System.Text.RegularExpressions;

namespace GameOver.Devices.Domain.Accounts;

// The SIDs of accounts of real people: S-1-5-21 (local and domain) and S-1-12-1 (Microsoft Entra).
public static partial class AccountSid
{
    public const int MaxLength = 64;

    public static bool IsValid(string? value)
    {
        if (value is null || value.Length > MaxLength)
            return false;

        var match = Pattern().Match(value);
        return match.Success && match.Groups["number"].Captures.All(number => IsUInt32(number.Value));
    }

    private static bool IsUInt32(string number) =>
        uint.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    // [0-9], not \d, which matches the digits of every script; \z, not $, which also matches before a final newline.
    [GeneratedRegex(@"\AS-1-(?:5-21|12-1)(?:-(?<number>0|[1-9][0-9]*)){4}\z")]
    private static partial Regex Pattern();
}
