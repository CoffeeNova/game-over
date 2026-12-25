using System.Globalization;

namespace GameOver.BuildingBlocks.Contracts.Localization;

public sealed record Locale
{
    private static readonly Locale _english = new("en-US");
    private static readonly Locale _russian = new("ru-RU");
    private static readonly Locale _spanish = new("es-ES");
    private static readonly Locale _portuguese = new("pt-BR");
    private static readonly Locale _simplifiedChinese = new("zh-Hans");
    private static readonly Locale _italian = new("it-IT");
    private static readonly Locale _french = new("fr-FR");

    // Fixed table: tags are never parsed with CultureInfo, and Traditional Chinese (zh-TW, zh-HK, zh-Hant) is
    // deliberately absent so it falls back to the default.
    private static readonly Dictionary<string, Locale> _lookup = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en-US"] = _english,
        ["ru-RU"] = _russian,
        ["es-ES"] = _spanish,
        ["pt-BR"] = _portuguese,
        ["zh-Hans"] = _simplifiedChinese,
        ["it-IT"] = _italian,
        ["fr-FR"] = _french,
        ["en"] = _english,
        ["ru"] = _russian,
        ["es"] = _spanish,
        ["pt"] = _portuguese,
        ["zh"] = _simplifiedChinese,
        ["it"] = _italian,
        ["fr"] = _french,
        ["zh-CN"] = _simplifiedChinese,
        ["zh-SG"] = _simplifiedChinese,
        ["pt-PT"] = _portuguese,
        ["en-GB"] = _english,
        ["es-MX"] = _spanish,
    };

    // A tag that is not in the table falls back to its primary language, but only for these languages: Chinese stays
    // on the explicit list so that Traditional Chinese does not end up in Simplified.
    private static readonly HashSet<string> _fallbackLanguages =
    [
        with(StringComparer.OrdinalIgnoreCase),
        "en",
        "ru",
        "es",
        "pt",
        "it",
        "fr",
    ];

    public const int MaxAcceptLanguageLength = 256;

    private const int MaxTagLength = 35;
    private const int MaxSubtagLength = 8;
    private const string QualityPrefix = "q=";

    private Locale(string tag)
    {
        Tag = tag;
    }

    public static Locale Default { get; } = _english;

    public static IReadOnlyList<Locale> All { get; } =
    [Default, _russian, _spanish, _portuguese, _simplifiedChinese, _italian, _french];

    public string Tag { get; }

    public static Locale? Match(string? tag)
    {
        if (tag is null)
            return null;

        if (_lookup.TryGetValue(tag, out var locale))
            return locale;

        return IsWellFormed(tag) ? MatchPrimaryLanguage(tag) : null;
    }

    public static Locale FromRequest(string? explicitTag, string? acceptLanguage) =>
        Match(explicitTag) ?? MatchAcceptLanguage(acceptLanguage) ?? Default;

    public override string ToString() => Tag;

    // Letters, digits, and hyphens only, subtags of 1 to 8 characters, and a length cap: nothing else is looked at.
    private static bool IsWellFormed(string tag) =>
        tag.Length <= MaxTagLength
        && tag.Split('-')
            .All(subtag => subtag.Length is >= 1 and <= MaxSubtagLength && subtag.All(char.IsAsciiLetterOrDigit));

    private static Locale? MatchPrimaryLanguage(string wellFormedTag)
    {
        var primary = wellFormedTag.Split('-')[0];
        return _fallbackLanguages.Contains(primary) ? _lookup[primary] : null;
    }

    private static Locale? MatchAcceptLanguage(string? header)
    {
        if (string.IsNullOrEmpty(header))
            return null;

        return LimitLength(header)
            .Split(',')
            .Select(ParseEntry)
            .OfType<WeightedTag>()
            .OrderByDescending(entry => entry.Quality)
            .Select(entry => Match(entry.Tag))
            .FirstOrDefault(locale => locale is not null);
    }

    // Only the first MaxAcceptLanguageLength characters are read. An entry cut by the limit is dropped, because its
    // beginning could be a different, valid tag ("fr-CA" cut to "fr").
    private static string LimitLength(string header)
    {
        if (header.Length <= MaxAcceptLanguageLength)
            return header;

        var kept = header[..MaxAcceptLanguageLength];
        if (header[MaxAcceptLanguageLength] == ',')
            return kept;

        var lastSeparator = kept.LastIndexOf(',');
        return lastSeparator < 0 ? string.Empty : kept[..lastSeparator];
    }

    private static WeightedTag? ParseEntry(string entry)
    {
        var parts = entry.Split(';', 2, StringSplitOptions.TrimEntries);
        var quality = ParseQuality(parts.Length > 1 ? parts[1] : null);
        return quality is > 0 ? new WeightedTag(parts[0], quality.Value) : null;
    }

    private static double? ParseQuality(string? parameter)
    {
        if (parameter is null)
            return 1;
        if (!parameter.StartsWith(QualityPrefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var isNumber = double.TryParse(
            parameter.AsSpan(QualityPrefix.Length),
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out var quality
        );
        return isNumber && quality <= 1 ? quality : null;
    }

    private sealed record WeightedTag(string Tag, double Quality);
}
