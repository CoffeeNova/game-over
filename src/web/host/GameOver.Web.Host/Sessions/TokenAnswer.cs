using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameOver.Web.Host.Sessions;

// The body of a token endpoint answer: tokens on success, an error code otherwise.
internal sealed record TokenAnswer(
    [property: JsonPropertyName("access_token")] string? AccessToken,
    [property: JsonPropertyName("refresh_token")] string? RefreshToken,
    [property: JsonPropertyName("id_token")] string? IdToken,
    [property: JsonPropertyName("expires_in")] int? ExpiresIn,
    [property: JsonPropertyName("error")] string? Error
)
{
    // Null when the body is not a JSON object with these fields.
    public static TokenAnswer? Parse(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<TokenAnswer>(body, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            // The caller reports the answer as unreadable; the exception could quote the body, which holds tokens.
            return null;
        }
    }

    // The generated text of a record holds every value, and tokens must never reach a log.
    public override string ToString() => nameof(TokenAnswer);
}
