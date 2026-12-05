using System.Text;
using System.Text.Json;
using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Emitters;

/// <summary>
/// Writes the JSON schema for theme files from <see cref="TokenCatalog"/>. Editors use it for completion and
/// highlighting; the build validates with <see cref="Themes.ThemeLoader"/>, which applies the same rules and more.
/// </summary>
internal static class SchemaEmitter
{
    public static string Emit()
    {
        using var stream = new MemoryStream();
        using (
            var writer = new Utf8JsonWriter(
                stream,
                new JsonWriterOptions
                {
                    Indented = true,
                    IndentSize = 2,
                    NewLine = "\n",
                }
            )
        )
        {
            writer.WriteStartObject();
            writer.WriteString("$schema", "https://json-schema.org/draft/2020-12/schema");
            writer.WriteString("title", "Game Over theme");
            writer.WriteString(
                "description",
                "Generated from the token catalog in GameOver.Shared.Theming. Do not edit. See docs/architecture/theming.md."
            );
            writer.WriteString("type", "object");
            writer.WriteBoolean("additionalProperties", false);
            WriteStrings(writer, "required", ["tokens"]);
            writer.WriteStartObject("properties");
            writer.WriteStartObject("$schema");
            writer.WriteString("type", "string");
            writer.WriteEndObject();
            WriteTokens(writer);
            writer.WriteEndObject();
            WriteDefinitions(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void WriteTokens(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("tokens");
        writer.WriteString("type", "object");
        writer.WriteBoolean("additionalProperties", false);
        WriteStrings(writer, "required", TokenCatalog.Tokens.Select(token => token.Name));
        writer.WriteStartObject("properties");
        foreach (var token in TokenCatalog.Tokens)
        {
            writer.WriteStartObject(token.Name);
            writer.WriteString("$ref", "#/$defs/" + DefinitionName(token.Type));
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteDefinitions(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("$defs");

        writer.WriteStartObject("color");
        writer.WriteString("type", "string");
        writer.WriteString("pattern", "^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$");
        writer.WriteEndObject();

        writer.WriteStartObject("dimension");
        writer.WriteString("type", "number");
        writer.WriteNumber("minimum", 0);
        writer.WriteEndObject();

        writer.WriteStartObject("fontFamily");
        writer.WriteString("type", "array");
        writer.WriteNumber("minItems", 1);
        writer.WriteStartObject("items");
        writer.WriteString("type", "string");
        writer.WriteNumber("minLength", 1);
        writer.WriteEndObject();
        writer.WriteEndObject();

        writer.WriteStartObject("fontWeight");
        writer.WriteStartArray("enum");
        for (var weight = 100; weight <= 900; weight += 100)
            writer.WriteNumberValue(weight);
        writer.WriteEndArray();
        writer.WriteEndObject();

        writer.WriteStartObject("shadow");
        writer.WriteString("type", "object");
        writer.WriteBoolean("additionalProperties", false);
        WriteStrings(writer, "required", ["x", "y", "blur", "spread", "color"]);
        writer.WriteStartObject("properties");
        WriteNumberProperty(writer, "x", minimum: null);
        WriteNumberProperty(writer, "y", minimum: null);
        WriteNumberProperty(writer, "blur", minimum: 0);
        WriteNumberProperty(writer, "spread", minimum: null);
        writer.WriteStartObject("color");
        writer.WriteString("$ref", "#/$defs/color");
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();

        writer.WriteEndObject();
    }

    private static string DefinitionName(TokenType type) =>
        type switch
        {
            TokenType.Color => "color",
            TokenType.Dimension or TokenType.Radius => "dimension",
            TokenType.FontFamily => "fontFamily",
            TokenType.FontWeight => "fontWeight",
            TokenType.Shadow => "shadow",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown token type."),
        };

    private static void WriteNumberProperty(Utf8JsonWriter writer, string name, int? minimum)
    {
        writer.WriteStartObject(name);
        writer.WriteString("type", "number");
        if (minimum is { } value)
            writer.WriteNumber("minimum", value);
        writer.WriteEndObject();
    }

    private static void WriteStrings(Utf8JsonWriter writer, string name, IEnumerable<string> values)
    {
        writer.WriteStartArray(name);
        foreach (var value in values)
            writer.WriteStringValue(value);
        writer.WriteEndArray();
    }
}
