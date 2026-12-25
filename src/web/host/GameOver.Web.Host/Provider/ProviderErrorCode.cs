using System.Text.RegularExpressions;

namespace GameOver.Web.Host.Provider;

internal static partial class ProviderErrorCode
{
    private const string Unknown = "unknown";

    // The value comes from outside. OAuth codes are short words, so free text, which may be personal, is not logged.
    public static string ForLog(string? code) => code is not null && Code().IsMatch(code) ? code : Unknown;

    [GeneratedRegex(@"\A[a-z_]{1,64}\z")]
    private static partial Regex Code();
}
