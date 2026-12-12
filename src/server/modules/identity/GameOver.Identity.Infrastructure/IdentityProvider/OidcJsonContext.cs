using System.Text.Json.Serialization;
using GameOver.Identity.Infrastructure.IdentityProvider.Models;

namespace GameOver.Identity.Infrastructure.IdentityProvider;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(UserInfoResponse))]
internal sealed partial class OidcJsonContext : JsonSerializerContext;
