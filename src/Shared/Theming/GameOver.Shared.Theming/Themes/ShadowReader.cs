using System.Text.Json;
using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Themes;

/// <summary>Reads a shadow token: an object with exactly the <see cref="ShadowProperties.All"/> properties.</summary>
internal static class ShadowReader
{
    private static readonly string _propertyList = string.Join(", ", ShadowProperties.All);
    private static readonly string _lengthList = string.Join(", ", ShadowProperties.Lengths);

    public static TokenValueResult Read(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return ValueProblem.WrongType($"an object with {_propertyList}");

        if (FindNameProblem(element) is { } nameProblem)
            return nameProblem;

        var values = element.EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
        if (FindLengthProblem(values) is { } lengthProblem)
            return lengthProblem;

        if (HexColor.Parse(values[ShadowProperties.Color]) is not { } color)
            return Invalid($"{ShadowProperties.Color} must be {HexColor.Formats}");

        return Create(values, color);
    }

    private static ValueProblem? FindNameProblem(JsonElement element)
    {
        if (FindDuplicateName(element) is { } duplicate)
            return Duplicate(duplicate);

        HashSet<string> names =
        [
            with(StringComparer.Ordinal),
            .. element.EnumerateObject().Select(property => property.Name),
        ];
        return names.SetEquals(ShadowProperties.All)
            ? null
            : Invalid($"it must have exactly the properties {_propertyList}");
    }

    private static string? FindDuplicateName(JsonElement element) =>
        element
            .EnumerateObject()
            .GroupBy(property => property.Name, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1)
            ?.Key;

    private static ValueProblem? FindLengthProblem(Dictionary<string, JsonElement> values)
    {
        if (!ShadowProperties.Lengths.All(name => IsFiniteNumber(values[name])))
            return Invalid($"{_lengthList} must be finite numbers of pixels");

        return values[ShadowProperties.Blur].GetDouble() < 0
            ? Invalid($"{ShadowProperties.Blur} must be zero or more")
            : null;
    }

    private static bool IsFiniteNumber(JsonElement element) =>
        element.ValueKind == JsonValueKind.Number && double.IsFinite(element.GetDouble());

    private static ShadowValue Create(Dictionary<string, JsonElement> values, ColorValue color) =>
        new(
            values[ShadowProperties.X].GetDouble(),
            values[ShadowProperties.Y].GetDouble(),
            values[ShadowProperties.Blur].GetDouble(),
            values[ShadowProperties.Spread].GetDouble(),
            color
        );

    private static ValueProblem Duplicate(string name) =>
        new(ThemeErrorCodes.DuplicateKey, $"Invalid shadow: property '{name}' appears more than once.");

    private static ValueProblem Invalid(string reason) => ValueProblem.InvalidValue($"Invalid shadow: {reason}.");
}
