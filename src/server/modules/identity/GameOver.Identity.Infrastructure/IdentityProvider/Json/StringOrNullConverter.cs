using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Json;

// A claim that is not a JSON string counts as missing, so a provider sending another type cannot fail the request.
internal sealed class StringOrNullConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
            return reader.GetString();

        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value is null)
            writer.WriteNullValue();
        else
            writer.WriteStringValue(value);
    }
}
