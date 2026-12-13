using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Models;

internal sealed record UserInfoResponse(
    string? Sub,
    string? Email,
    [property: JsonConverter(typeof(BooleanOrNullConverter))] bool? EmailVerified,
    [property: JsonConverter(typeof(StringOrNullConverter))] string? GivenName
);

// A claim that is not a JSON string counts as missing, so a provider sending another type cannot fail the request.
internal sealed class StringOrNullConverter : JsonConverter<string?>
{
    public override bool HandleNull => true;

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
