namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel.Models;

internal sealed record CreateUserRequest(
    string OrganizationId,
    string UserId,
    string Username,
    MachineDetails Machine,
    IReadOnlyList<MetadataEntry> Metadata
);

internal sealed record MachineDetails(string Name, string AccessTokenType);

internal sealed record MetadataEntry(string Key, byte[] Value);

internal sealed record SetMetadataRequest(IReadOnlyList<MetadataEntry> Metadata);

internal sealed record UserResponse(UserItem? User);

internal sealed record UserItem(string? UserId, string? State);
