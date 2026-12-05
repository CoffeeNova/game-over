using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Themes;

/// <summary>
/// Parses and validates a theme file against <see cref="TokenCatalog"/>. Reports every problem, not only the first,
/// so one build shows all mistakes in a theme. Reused at runtime by server-delivered themes (E10-F05).
/// </summary>
internal static partial class ThemeLoader
{
    private static readonly JsonDocumentOptions _options = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
    };

    private static readonly Dictionary<string, TokenDefinition> _catalog = TokenCatalog.Tokens.ToDictionary(
        token => token.Name,
        StringComparer.Ordinal
    );

    private static readonly string _shadowPropertyList = string.Join(", ", ShadowProperties.All);
    private static readonly string _shadowLengthList = string.Join(", ", ShadowProperties.Lengths);

    public static ThemeLoadResult Load(string themeId, string json)
    {
        List<ThemeIssue> issues = [];
        if (!ThemeIdPattern().IsMatch(themeId))
        {
            issues.Add(
                Issue(
                    ThemeErrorCodes.InvalidThemeId,
                    null,
                    $"Theme ID '{themeId}' must be lowercase letters, digits, and hyphens, starting with a letter; it is the file name without extension."
                )
            );
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, _options);
        }
        catch (JsonException exception)
        {
            issues.Add(Issue(ThemeErrorCodes.InvalidJson, null, $"Invalid JSON: {exception.Message}"));
            return new ThemeValidationError(issues);
        }

        using (document)
        {
            var tokens = ReadRoot(document.RootElement, issues);
            if (issues.Count > 0 || tokens is null)
                return new ThemeValidationError(issues);

            return new Theme(
                themeId,
                [.. TokenCatalog.Tokens.Select(definition => new ThemeToken(definition, tokens[definition.Name]))]
            );
        }
    }

    private static Dictionary<string, TokenValue>? ReadRoot(JsonElement root, List<ThemeIssue> issues)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            issues.Add(
                Issue(
                    ThemeErrorCodes.InvalidStructure,
                    null,
                    $"The file must be a JSON object with a '{ThemeFile.TokensProperty}' object."
                )
            );
            return null;
        }

        Dictionary<string, TokenValue>? tokens = null;
        var seenTokensProperty = false;
        HashSet<string> seen = [with(StringComparer.Ordinal)];
        foreach (var property in root.EnumerateObject())
        {
            if (!seen.Add(property.Name))
            {
                issues.Add(
                    Issue(ThemeErrorCodes.DuplicateKey, null, $"Property '{property.Name}' appears more than once.")
                );
                continue;
            }

            switch (property.Name)
            {
                case ThemeFile.SchemaProperty when property.Value.ValueKind == JsonValueKind.String:
                    break;
                case ThemeFile.TokensProperty when property.Value.ValueKind == JsonValueKind.Object:
                    seenTokensProperty = true;
                    tokens = ReadTokens(property.Value, issues);
                    break;
                default:
                    issues.Add(
                        Issue(
                            ThemeErrorCodes.InvalidStructure,
                            null,
                            $"Unexpected top-level property '{property.Name}' or wrong type; allowed are '{ThemeFile.SchemaProperty}' (string) and '{ThemeFile.TokensProperty}' (object)."
                        )
                    );
                    break;
            }
        }

        if (!seenTokensProperty && !issues.Any(issue => issue.Code == ThemeErrorCodes.InvalidStructure))
        {
            issues.Add(
                Issue(
                    ThemeErrorCodes.InvalidStructure,
                    null,
                    $"The file must contain a '{ThemeFile.TokensProperty}' object."
                )
            );
        }

        return tokens;
    }

    private static Dictionary<string, TokenValue> ReadTokens(JsonElement tokensElement, List<ThemeIssue> issues)
    {
        Dictionary<string, TokenValue> tokens = [with(StringComparer.Ordinal)];
        HashSet<string> seen = [with(StringComparer.Ordinal)];
        foreach (var property in tokensElement.EnumerateObject())
        {
            if (!seen.Add(property.Name))
            {
                issues.Add(Issue(ThemeErrorCodes.DuplicateKey, property.Name, "Token appears more than once."));
                continue;
            }

            if (!_catalog.TryGetValue(property.Name, out var definition))
            {
                issues.Add(
                    Issue(ThemeErrorCodes.UnknownToken, property.Name, "Unknown token; it is not in the token catalog.")
                );
                continue;
            }

            var value = ReadValue(definition, property.Value, issues);
            if (value is not null)
                tokens[definition.Name] = value;
        }

        foreach (var definition in TokenCatalog.Tokens.Where(definition => !seen.Contains(definition.Name)))
        {
            issues.Add(
                Issue(
                    ThemeErrorCodes.MissingToken,
                    definition.Name,
                    "Token is missing; every theme defines every catalog token."
                )
            );
        }

        return tokens;
    }

    private static TokenValue? ReadValue(TokenDefinition definition, JsonElement element, List<ThemeIssue> issues) =>
        definition.Type switch
        {
            TokenType.Color => ReadColorToken(definition, element, issues),
            TokenType.Dimension or TokenType.Radius => ReadDimension(definition, element, issues),
            TokenType.FontFamily => ReadFontFamily(definition, element, issues),
            TokenType.FontWeight => ReadFontWeight(definition, element, issues),
            TokenType.Shadow => ReadShadow(definition, element, issues),
            _ => throw new ArgumentOutOfRangeException(nameof(definition), definition.Type, "Unknown token type."),
        };

    private static TokenValue? ReadColorToken(TokenDefinition definition, JsonElement element, List<ThemeIssue> issues)
    {
        if (element.ValueKind != JsonValueKind.String)
            return WrongType(definition, "a string '#RRGGBB' or '#RRGGBBAA'", issues);

        var color = ParseColor(element.GetString()!);
        if (color is null)
        {
            issues.Add(
                Issue(
                    ThemeErrorCodes.InvalidValue,
                    definition.Name,
                    $"{element.GetRawText()} is not a color; use '#RRGGBB' or '#RRGGBBAA'."
                )
            );
        }

        return color;
    }

    private static TokenValue? ReadDimension(TokenDefinition definition, JsonElement element, List<ThemeIssue> issues)
    {
        if (element.ValueKind != JsonValueKind.Number)
            return WrongType(definition, "a number of pixels", issues);

        var pixels = element.GetDouble();
        if (double.IsFinite(pixels) && pixels >= 0)
            return new DimensionValue(pixels);

        issues.Add(
            Issue(
                ThemeErrorCodes.InvalidValue,
                definition.Name,
                $"{element.GetRawText()} is out of range; dimensions are finite numbers of zero or more pixels."
            )
        );
        return null;
    }

    private static TokenValue? ReadFontWeight(TokenDefinition definition, JsonElement element, List<ThemeIssue> issues)
    {
        if (element.ValueKind != JsonValueKind.Number)
            return WrongType(definition, $"a number from {FontWeightValue.Min} to {FontWeightValue.Max}", issues);

        if (element.TryGetInt32(out var weight) && IsFontWeight(weight))
            return new FontWeightValue(weight);

        issues.Add(
            Issue(
                ThemeErrorCodes.InvalidValue,
                definition.Name,
                $"{element.GetRawText()} is not a font weight; use {FontWeightValue.Min}, {FontWeightValue.Min + FontWeightValue.Step}, ..., {FontWeightValue.Max}."
            )
        );
        return null;
    }

    private static bool IsFontWeight(int weight) =>
        weight is >= FontWeightValue.Min and <= FontWeightValue.Max && weight % FontWeightValue.Step == 0;

    private static TokenValue? ReadFontFamily(TokenDefinition definition, JsonElement element, List<ThemeIssue> issues)
    {
        if (element.ValueKind != JsonValueKind.Array)
            return WrongType(definition, "an array of font family names", issues);

        var entries = element.EnumerateArray().ToList();
        if (entries.Count == 0 || entries.Any(entry => entry.ValueKind != JsonValueKind.String))
            return InvalidFontFamily(definition, "it must be a non-empty array of strings", issues);

        var names = entries.Select(entry => entry.GetString()!).ToList();
        var generic = GenericFontFamilies.All.Contains(names[^1]) ? names[^1] : null;
        if (generic is not null)
            names.RemoveAt(names.Count - 1);

        if (names.Count == 0)
        {
            return InvalidFontFamily(
                definition,
                "it needs at least one named family before the generic family",
                issues
            );
        }

        if (names.Any(GenericFontFamilies.All.Contains))
            return InvalidFontFamily(definition, "a generic family is allowed only as the last entry", issues);

        if (names.Any(name => !SafeFontNamePattern().IsMatch(name)))
        {
            return InvalidFontFamily(
                definition,
                "names must be non-empty, without leading or trailing spaces, and must not contain \" , ; { } < > & \\ or control characters",
                issues
            );
        }

        return new FontFamilyValue(names, generic);
    }

    private static TokenValue? ReadShadow(TokenDefinition definition, JsonElement element, List<ThemeIssue> issues)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return WrongType(definition, $"an object with {_shadowPropertyList}", issues);

        var properties = element.EnumerateObject().ToList();
        var names = properties.Select(property => property.Name).ToList();
        if (names.Count != ShadowProperties.All.Count || !ShadowProperties.All.All(names.Contains))
            return InvalidShadow(definition, $"it must have exactly the properties {_shadowPropertyList}", issues);

        var values = properties.ToDictionary(
            property => property.Name,
            property => property.Value,
            StringComparer.Ordinal
        );
        var finiteNumbers = ShadowProperties.Lengths.All(name =>
            values[name].ValueKind == JsonValueKind.Number && double.IsFinite(values[name].GetDouble())
        );
        if (!finiteNumbers)
            return InvalidShadow(definition, $"{_shadowLengthList} must be finite numbers of pixels", issues);

        var blur = values[ShadowProperties.Blur].GetDouble();
        if (blur < 0)
            return InvalidShadow(definition, $"{ShadowProperties.Blur} must be zero or more", issues);

        var colorElement = values[ShadowProperties.Color];
        var color = colorElement.ValueKind == JsonValueKind.String ? ParseColor(colorElement.GetString()!) : null;
        if (color is null)
            return InvalidShadow(definition, $"{ShadowProperties.Color} must be '#RRGGBB' or '#RRGGBBAA'", issues);

        return new ShadowValue(
            values[ShadowProperties.X].GetDouble(),
            values[ShadowProperties.Y].GetDouble(),
            blur,
            values[ShadowProperties.Spread].GetDouble(),
            color
        );
    }

    private static ColorValue? ParseColor(string text)
    {
        if (!ColorPattern().IsMatch(text))
            return null;

        var hex = text.AsSpan(1);
        var alpha = hex.Length == 8 ? ParseByte(hex[6..8]) : (byte)255;
        return new ColorValue(ParseByte(hex[..2]), ParseByte(hex[2..4]), ParseByte(hex[4..6]), alpha);
    }

    private static byte ParseByte(ReadOnlySpan<char> hex) =>
        byte.Parse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

    private static TokenValue? WrongType(TokenDefinition definition, string expected, List<ThemeIssue> issues)
    {
        issues.Add(Issue(ThemeErrorCodes.WrongType, definition.Name, $"Wrong JSON type; expected {expected}."));
        return null;
    }

    private static TokenValue? InvalidFontFamily(TokenDefinition definition, string reason, List<ThemeIssue> issues)
    {
        issues.Add(Issue(ThemeErrorCodes.InvalidValue, definition.Name, $"Invalid font family: {reason}."));
        return null;
    }

    private static TokenValue? InvalidShadow(TokenDefinition definition, string reason, List<ThemeIssue> issues)
    {
        issues.Add(Issue(ThemeErrorCodes.InvalidValue, definition.Name, $"Invalid shadow: {reason}."));
        return null;
    }

    private static ThemeIssue Issue(string code, string? token, string message) => new(code, token, message);

    // \z, not $: in .NET, $ also matches before a final newline.
    [GeneratedRegex(@"^[a-z][a-z0-9-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ThemeIdPattern();

    [GeneratedRegex(@"^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})\z", RegexOptions.CultureInvariant)]
    private static partial Regex ColorPattern();

    [GeneratedRegex(
        """^[^\s",;{}<>&\\\p{Cc}](?:[^",;{}<>&\\\p{Cc}]*[^\s",;{}<>&\\\p{Cc}])?\z""",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex SafeFontNamePattern();
}
