namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal interface IZitadelManagementTokens
{
    Task<string> Get(CancellationToken cancellationToken);
}
