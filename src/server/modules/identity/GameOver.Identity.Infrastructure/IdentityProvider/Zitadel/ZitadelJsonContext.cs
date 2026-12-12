using System.Text.Json.Serialization;
using GameOver.Identity.Infrastructure.IdentityProvider.Zitadel.Models;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SessionSearchRequest))]
[JsonSerializable(typeof(SessionSearchResponse))]
[JsonSerializable(typeof(TokenResponse))]
internal sealed partial class ZitadelJsonContext : JsonSerializerContext;
