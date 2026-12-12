namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal interface IZitadelClient
{
    Task DeleteUser(string userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> SearchSessions(string userId, CancellationToken cancellationToken);

    Task DeleteSession(string sessionId, CancellationToken cancellationToken);
}
