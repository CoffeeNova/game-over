using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace GameOver.Web.Host.Sessions;

internal sealed record TokenAnswer(
    [property: JsonPropertyName(OpenIdConnectParameterNames.AccessToken)] string? AccessToken,
    [property: JsonPropertyName(OpenIdConnectParameterNames.RefreshToken)] string? RefreshToken,
    [property: JsonPropertyName(OpenIdConnectParameterNames.IdToken)] string? IdToken,
    [property: JsonPropertyName(OpenIdConnectParameterNames.ExpiresIn)] int? ExpiresIn,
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
