using System.Text.Json;
using System.Text.RegularExpressions;
using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Themes;

internal static partial class FontFamilyReader
{
    public static TokenValueResult Read(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array)
            return ValueProblem.WrongType("an array of font family names");

        if (element.GetArrayLength() == 0 || element.EnumerateArray().Any(IsNotString))
            return Invalid("it must be a non-empty array of strings");

        List<string> names = [.. element.EnumerateArray().Select(entry => entry.GetString()!)];
        var generic = RemoveGenericFamily(names);
        if (FindProblem(names) is { } problem)
            return problem;

        return new FontFamilyValue(names, generic);
    }

    private static bool IsNotString(JsonElement entry) => entry.ValueKind != JsonValueKind.String;

    private static string? RemoveGenericFamily(List<string> names)
    {
        var last = names[^1];
        if (!GenericFontFamilies.All.Contains(last))
            return null;

        names.RemoveAt(names.Count - 1);
        return last;
    }

    private static ValueProblem? FindProblem(List<string> names)
    {
        if (names.Count == 0)
            return Invalid("it needs at least one named family before the generic family");

        if (names.Any(GenericFontFamilies.All.Contains))
            return Invalid("a generic family is allowed only as the last entry");

        if (names.Any(name => !SafeNamePattern().IsMatch(name)))
        {
            return Invalid(
                "names must be non-empty, without leading or trailing spaces, and must not contain \" , ; { } < > & \\ or control characters"
            );
        }

        return null;
    }

    private static ValueProblem Invalid(string reason) => ValueProblem.InvalidValue($"Invalid font family: {reason}.");

    // CssEmitter writes names into quoted CSS strings without escaping, so these characters must never pass.
    [GeneratedRegex(
        """^[^\s",;{}<>&\\\p{Cc}](?:[^",;{}<>&\\\p{Cc}]*[^\s",;{}<>&\\\p{Cc}])?\z""",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex SafeNamePattern();
}
