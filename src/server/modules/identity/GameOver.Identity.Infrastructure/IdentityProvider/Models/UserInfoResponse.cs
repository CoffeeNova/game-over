using System.Text.Json.Serialization;
using GameOver.Identity.Infrastructure.IdentityProvider.Json;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Models;

internal sealed record UserInfoResponse(
    string? Sub,
    string? Email,
    [property: JsonConverter(typeof(BooleanOrNullConverter))] bool? EmailVerified,
    [property: JsonConverter(typeof(StringOrNullConverter))] string? GivenName
);
