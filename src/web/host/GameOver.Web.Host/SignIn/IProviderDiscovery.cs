namespace GameOver.Web.Host.SignIn;

internal interface IProviderDiscovery
{
    Task<bool> IsAvailable(CancellationToken cancellationToken);
}
