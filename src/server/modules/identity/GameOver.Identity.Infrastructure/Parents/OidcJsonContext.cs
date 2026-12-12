using System.Text.Json.Serialization;

namespace GameOver.Identity.Infrastructure.Parents;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(UserInfoResponse))]
internal sealed partial class OidcJsonContext : JsonSerializerContext;
