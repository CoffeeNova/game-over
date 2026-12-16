using System.Text.RegularExpressions;
using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Devices.Domain.Devices;

public static partial class ClientVersions
{
    public const int OsVersionMaxLength = 100;

    public const int ClientVersionMaxLength = 50;

    public const string Pattern = "^[0-9A-Za-z .()_+-]+$";

    /// <summary>Returns a validation error for invalid client text, or null when both values are valid.</summary>
    public static ValidationError? Validate(string? osVersion, string? clientVersion)
    {
        if (!IsValid(osVersion, OsVersionMaxLength))
            return InvalidOsVersion();
        if (!IsValid(clientVersion, ClientVersionMaxLength))
            return InvalidClientVersion();

        return null;
    }

    private static bool IsValid(string? value, int maxLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maxLength && AllowedText().IsMatch(value);

    private static ValidationError InvalidOsVersion() =>
        new([$"The OS version must have 1 to {OsVersionMaxLength} allowed characters and not be only spaces."]);

    private static ValidationError InvalidClientVersion() =>
        new([$"The client version must have 1 to {ClientVersionMaxLength} allowed characters and not be only spaces."]);

    // The final \z prevents $ from accepting a trailing newline.
    [GeneratedRegex(Pattern + @"\z", RegexOptions.CultureInvariant)]
    private static partial Regex AllowedText();
}
