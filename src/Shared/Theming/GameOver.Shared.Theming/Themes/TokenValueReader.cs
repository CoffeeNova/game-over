using System.Text.Json;
using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Themes;

/// <summary>Reads one token value from its JSON element according to the token type.</summary>
internal static class TokenValueReader
{
    public static TokenValueResult Read(TokenType type, JsonElement element) =>
        type switch
        {
            TokenType.Color => ReadColor(element),
            TokenType.Dimension => ReadLength(element, static pixels => new DimensionValue(pixels)),
            TokenType.Radius => ReadLength(element, static pixels => new RadiusValue(pixels)),
            TokenType.FontFamily => FontFamilyReader.Read(element),
            TokenType.FontWeight => ReadFontWeight(element),
            TokenType.Shadow => ShadowReader.Read(element),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown token type."),
        };

    private static TokenValueResult ReadColor(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.String)
            return ValueProblem.WrongType($"a string {HexColor.Formats}");

        if (HexColor.Parse(element) is { } color)
            return color;

        return ValueProblem.InvalidValue($"{element.GetRawText()} is not a color; use {HexColor.Formats}.");
    }

    private static TokenValueResult ReadLength(JsonElement element, Func<double, TokenValue> create)
    {
        if (element.ValueKind != JsonValueKind.Number)
            return ValueProblem.WrongType("a number of pixels");

        var pixels = element.GetDouble();
        if (double.IsFinite(pixels) && pixels >= 0)
            return create(pixels);

        return ValueProblem.InvalidValue(
            $"{element.GetRawText()} is out of range; dimensions are finite numbers of zero or more pixels."
        );
    }

    private static TokenValueResult ReadFontWeight(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Number)
            return ValueProblem.WrongType($"a number from {FontWeightValue.Min} to {FontWeightValue.Max}");

        var weight = element.GetDouble();
        if (IsFontWeight(weight))
            return new FontWeightValue((int)weight);

        return ValueProblem.InvalidValue(
            $"{element.GetRawText()} is not a font weight; use {FontWeightValue.Min}, {FontWeightValue.Min + FontWeightValue.Step}, ..., {FontWeightValue.Max}."
        );
    }

    // Compared as a double: 400.0 and 4e2 are the same JSON number as 400, as in the JSON schema.
    private static bool IsFontWeight(double weight) =>
        weight is >= FontWeightValue.Min and <= FontWeightValue.Max && weight % FontWeightValue.Step == 0;
}
