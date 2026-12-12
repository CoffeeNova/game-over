namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel.Models;

internal sealed record SessionSearchResponse(IReadOnlyList<SessionItem>? Sessions);
