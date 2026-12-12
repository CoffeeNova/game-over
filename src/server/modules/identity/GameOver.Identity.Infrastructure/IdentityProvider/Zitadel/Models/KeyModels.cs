namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel.Models;

internal sealed record AddKeyRequest(byte[] PublicKey, DateTimeOffset ExpirationDate);

internal sealed record AddKeyResponse(string? KeyId);

internal sealed record KeySearchRequest(IReadOnlyList<KeyFilter> Filters);

internal sealed record KeyFilter(IdFilter UserIdFilter);

internal sealed record IdFilter(string Id);

internal sealed record KeySearchResponse(IReadOnlyList<KeyItem>? Result);

internal sealed record KeyItem(string? Id);
