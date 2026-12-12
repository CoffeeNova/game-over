using System.Text.Json.Serialization;

namespace GameOver.Identity.Infrastructure.IdentityProvider;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(UserInfoResponse))]
internal sealed partial class OidcJsonContext : JsonSerializerContext;
