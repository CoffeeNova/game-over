using GameOver.Identity.Infrastructure.IdentityProvider.Zitadel.Models;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal interface IZitadelClient
{
    Task DeleteUser(string userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> SearchSessions(string userId, CancellationToken cancellationToken);

    Task DeleteSession(string sessionId, CancellationToken cancellationToken);

    Task<string> GetOrganizationId(CancellationToken cancellationToken);

    // Null when the user does not exist.
    Task<UserItem?> GetUser(string userId, CancellationToken cancellationToken);

    // False when a user with this ID already exists.
    Task<bool> CreateUser(CreateUserRequest request, CancellationToken cancellationToken);

    Task SetUserMetadata(string userId, SetMetadataRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListUserKeyIds(string userId, CancellationToken cancellationToken);

    Task RemoveUserKey(string userId, string keyId, CancellationToken cancellationToken);

    Task<string> AddUserKey(string userId, AddKeyRequest request, CancellationToken cancellationToken);

    // True also for a user that does not exist. False when Zitadel answered bad request, as for an inactive user.
    Task<bool> DeactivateUser(string userId, CancellationToken cancellationToken);
}
