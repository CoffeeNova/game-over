using System.Text;
using System.Text.Json;
using GameOver.Shared.Theming.Themes;
using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Emitters;

/// <summary>
/// Writes the JSON schema for theme files from <see cref="TokenCatalog"/>. Editors use it for completion and
/// highlighting; the build validates with <see cref="Themes.ThemeLoader"/>, which applies the same rules and more.
/// </summary>
internal static class SchemaEmitter
{
    private const string Definitions = "$defs";
    private const string ColorDefinition = "color";
    private const string DimensionDefinition = "dimension";
    private const string FontFamilyDefinition = "fontFamily";
    private const string FontWeightDefinition = "fontWeight";
    private const string ShadowDefinition = "shadow";

    private static readonly JsonWriterOptions _writerOptions = new()
    {
        Indented = true,
        IndentSize = 2,
        NewLine = "\n",
    };

    public static string Emit()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, _writerOptions))
            WriteRoot(writer);

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void WriteRoot(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", "https://json-schema.org/draft/2020-12/schema");
        writer.WriteString("title", "Game Over theme");
        writer.WriteString(
            "description",
            $"Generated from the token catalog in {GeneratedNotice.GeneratorName}. Do not edit. See docs/architecture/theming.md."
        );
        WriteClosedObjectHeader(writer, [ThemeFile.TokensProperty]);
        writer.WriteStartObject("properties");
        WriteTypedProperty(writer, ThemeFile.SchemaProperty, "string");
        WriteTokens(writer);
        writer.WriteEndObject();
        WriteDefinitions(writer);
        writer.WriteEndObject();
    }

    private static void WriteTokens(Utf8JsonWriter writer)
    {
        writer.WriteStartObject(ThemeFile.TokensProperty);
        WriteClosedObjectHeader(writer, TokenCatalog.Tokens.Select(token => token.Name));
        writer.WriteStartObject("properties");
        foreach (var token in TokenCatalog.Tokens)
            WriteReference(writer, token.Name, DefinitionName(token.Type));

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteDefinitions(Utf8JsonWriter writer)
    {
        writer.WriteStartObject(Definitions);
        WriteColorDefinition(writer);
        WriteDimensionDefinition(writer);
        WriteFontFamilyDefinition(writer);
        WriteFontWeightDefinition(writer);
        WriteShadowDefinition(writer);
        writer.WriteEndObject();
    }

    private static void WriteColorDefinition(Utf8JsonWriter writer)
    {
        writer.WriteStartObject(ColorDefinition);
        writer.WriteString("type", "string");
        writer.WriteString("pattern", "^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$");
        writer.WriteEndObject();
    }

    private static void WriteDimensionDefinition(Utf8JsonWriter writer) =>
        WriteNumberProperty(writer, DimensionDefinition, minimum: 0);

    private static void WriteFontFamilyDefinition(Utf8JsonWriter writer)
    {
        writer.WriteStartObject(FontFamilyDefinition);
        writer.WriteString("type", "array");
        writer.WriteNumber("minItems", 1);
        writer.WriteStartObject("items");
        writer.WriteString("type", "string");
        writer.WriteNumber("minLength", 1);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteFontWeightDefinition(Utf8JsonWriter writer)
    {
        writer.WriteStartObject(FontWeightDefinition);
        writer.WriteStartArray("enum");
        for (var weight = FontWeightValue.Min; weight <= FontWeightValue.Max; weight += FontWeightValue.Step)
            writer.WriteNumberValue(weight);

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteShadowDefinition(Utf8JsonWriter writer)
    {
        writer.WriteStartObject(ShadowDefinition);
        WriteClosedObjectHeader(writer, ShadowProperties.All);
        writer.WriteStartObject("properties");
        foreach (var length in ShadowProperties.Lengths)
            WriteNumberProperty(writer, length, minimum: length == ShadowProperties.Blur ? 0 : null);

        WriteReference(writer, ShadowProperties.Color, ColorDefinition);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static string DefinitionName(TokenType type) =>
        type switch
        {
            TokenType.Color => ColorDefinition,
            TokenType.Dimension or TokenType.Radius => DimensionDefinition,
            TokenType.FontFamily => FontFamilyDefinition,
            TokenType.FontWeight => FontWeightDefinition,
            TokenType.Shadow => ShadowDefinition,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown token type."),
        };

    /// <summary>Writes <c>type: object</c>, <c>additionalProperties: false</c>, and the required property names.</summary>
    private static void WriteClosedObjectHeader(Utf8JsonWriter writer, IEnumerable<string> required)
    {
        writer.WriteString("type", "object");
        writer.WriteBoolean("additionalProperties", false);
        writer.WriteStartArray("required");
        foreach (var name in required)
            writer.WriteStringValue(name);

        writer.WriteEndArray();
    }

    private static void WriteTypedProperty(Utf8JsonWriter writer, string name, string type)
    {
        writer.WriteStartObject(name);
        writer.WriteString("type", type);
        writer.WriteEndObject();
    }

    private static void WriteNumberProperty(Utf8JsonWriter writer, string name, int? minimum)
    {
        writer.WriteStartObject(name);
        writer.WriteString("type", "number");
        if (minimum is { } value)
            writer.WriteNumber("minimum", value);

        writer.WriteEndObject();
    }

    private static void WriteReference(Utf8JsonWriter writer, string name, string definition)
    {
        writer.WriteStartObject(name);
        writer.WriteString("$ref", $"#/{Definitions}/{definition}");
        writer.WriteEndObject();
    }
}
