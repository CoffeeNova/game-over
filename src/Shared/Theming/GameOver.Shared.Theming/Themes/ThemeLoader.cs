using System.Collections.Frozen;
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

    private static readonly FrozenDictionary<string, TokenDefinition> _catalog = TokenCatalog.Tokens.ToFrozenDictionary(
        token => token.Name,
        StringComparer.Ordinal
    );

    public static ThemeLoadResult Load(string themeId, string json)
    {
        List<ThemeIssue> issues = [];
        if (!ThemeIdPattern().IsMatch(themeId))
            issues.Add(InvalidThemeId(themeId));

        using var document = Parse(json, issues);
        var tokens = document is null ? null : ReadTokens(document.RootElement, issues);
        if (issues.Count > 0 || tokens is null)
            return new ThemeValidationError(issues);

        return new Theme(
            themeId,
            [.. TokenCatalog.Tokens.Select(definition => new ThemeToken(definition, tokens[definition.Name]))]
        );
    }

    private static JsonDocument? Parse(string json, List<ThemeIssue> issues)
    {
        try
        {
            return JsonDocument.Parse(json, _options);
        }
        catch (JsonException exception)
        {
            issues.Add(FileIssue(ThemeErrorCodes.InvalidJson, $"Invalid JSON: {exception.Message}"));
            return null;
        }
    }

    private static Dictionary<string, TokenValue>? ReadTokens(JsonElement root, List<ThemeIssue> issues)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            issues.Add(RootIsNotObject());
            return null;
        }

        return FindTokensObject(root, issues) is { } tokens ? ReadTokenValues(tokens, issues) : null;
    }

    private static JsonElement? FindTokensObject(JsonElement root, List<ThemeIssue> issues)
    {
        JsonElement? tokens = null;
        foreach (var property in DistinctProperties(root, issues, DuplicateTopLevelProperty))
        {
            if (Is(property, ThemeFile.TokensProperty, JsonValueKind.Object))
                tokens = property.Value;
            else if (!Is(property, ThemeFile.SchemaProperty, JsonValueKind.String))
                issues.Add(UnexpectedProperty(property.Name));
        }

        if (!root.TryGetProperty(ThemeFile.TokensProperty, out _))
            issues.Add(MissingTokensObject());

        return tokens;
    }

    private static Dictionary<string, TokenValue> ReadTokenValues(JsonElement tokens, List<ThemeIssue> issues)
    {
        Dictionary<string, TokenValue> values = [with(StringComparer.Ordinal)];
        foreach (var property in DistinctProperties(tokens, issues, DuplicateToken))
        {
            if (ReadToken(property, issues) is { } value)
                values[property.Name] = value;
        }

        ReportMissingTokens(tokens, issues);
        return values;
    }

    private static TokenValue? ReadToken(JsonProperty property, List<ThemeIssue> issues)
    {
        if (!_catalog.TryGetValue(property.Name, out var definition))
        {
            issues.Add(UnknownToken(property.Name));
            return null;
        }

        var result = TokenValueReader.Read(definition.Type, property.Value);
        if (result is ValueProblem problem)
            issues.Add(new(problem.Code, property.Name, problem.Message));

        return result is TokenValue value ? value : null;
    }

    private static void ReportMissingTokens(JsonElement tokens, List<ThemeIssue> issues)
    {
        var missing = TokenCatalog.Tokens.Where(definition => !tokens.TryGetProperty(definition.Name, out _));
        foreach (var definition in missing)
            issues.Add(MissingToken(definition.Name));
    }

    /// <summary>Returns the properties of an object in file order, reporting and skipping repeated names.</summary>
    private static List<JsonProperty> DistinctProperties(
        JsonElement element,
        List<ThemeIssue> issues,
        Func<string, ThemeIssue> duplicateIssue
    )
    {
        HashSet<string> seen = [with(StringComparer.Ordinal)];
        List<JsonProperty> distinct = [];
        foreach (var property in element.EnumerateObject())
        {
            if (seen.Add(property.Name))
                distinct.Add(property);
            else
                issues.Add(duplicateIssue(property.Name));
        }

        return distinct;
    }

    private static bool Is(JsonProperty property, string name, JsonValueKind kind) =>
        property.NameEquals(name) && property.Value.ValueKind == kind;

    private static ThemeIssue InvalidThemeId(string themeId) =>
        FileIssue(
            ThemeErrorCodes.InvalidThemeId,
            $"Theme ID '{themeId}' must be lowercase letters, digits, and hyphens, starting with a letter; it is the file name without extension."
        );

    private static ThemeIssue RootIsNotObject() =>
        FileIssue(
            ThemeErrorCodes.InvalidStructure,
            $"The file must be a JSON object with a '{ThemeFile.TokensProperty}' object."
        );

    private static ThemeIssue UnexpectedProperty(string name) =>
        FileIssue(
            ThemeErrorCodes.InvalidStructure,
            $"Unexpected top-level property '{name}' or wrong type; allowed are '{ThemeFile.SchemaProperty}' (string) and '{ThemeFile.TokensProperty}' (object)."
        );

    private static ThemeIssue MissingTokensObject() =>
        FileIssue(ThemeErrorCodes.InvalidStructure, $"The file must contain a '{ThemeFile.TokensProperty}' object.");

    private static ThemeIssue DuplicateTopLevelProperty(string name) =>
        FileIssue(ThemeErrorCodes.DuplicateKey, $"Property '{name}' appears more than once.");

    private static ThemeIssue UnknownToken(string name) =>
        new(ThemeErrorCodes.UnknownToken, name, "Unknown token; it is not in the token catalog.");

    private static ThemeIssue MissingToken(string name) =>
        new(ThemeErrorCodes.MissingToken, name, "Token is missing; every theme defines every catalog token.");

    private static ThemeIssue DuplicateToken(string name) =>
        new(ThemeErrorCodes.DuplicateKey, name, "Token appears more than once.");

    private static ThemeIssue FileIssue(string code, string message) => new(code, null, message);

    // \z, not $: in .NET, $ also matches before a final newline.
    [GeneratedRegex(@"^[a-z][a-z0-9-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ThemeIdPattern();
}
