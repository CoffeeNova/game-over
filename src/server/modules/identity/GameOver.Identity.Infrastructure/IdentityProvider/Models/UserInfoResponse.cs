using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Models;

internal sealed record UserInfoResponse(
    string? Sub,
    string? Email,
    [property: JsonConverter(typeof(BooleanOrNullConverter))] bool? EmailVerified
);

// A claim that is not a JSON Boolean counts as missing, the same as the token claim reader treats it.
internal sealed class BooleanOrNullConverter : JsonConverter<bool?>
{
    public override bool? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is JsonTokenType.True or JsonTokenType.False)
            return reader.GetBoolean();

        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, bool? value, JsonSerializerOptions options)
    {
        if (value is { } flag)
            writer.WriteBooleanValue(flag);
        else
            writer.WriteNullValue();
    }
}
