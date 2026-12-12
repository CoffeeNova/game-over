namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel.Models;

internal sealed record OrganizationResponse(OrganizationItem? Org);

internal sealed record OrganizationItem(string? Id);
