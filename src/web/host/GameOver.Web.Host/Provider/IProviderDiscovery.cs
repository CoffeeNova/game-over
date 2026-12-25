namespace GameOver.Web.Host.Provider;

internal interface IProviderDiscovery
{
    Task<bool> IsAvailable(CancellationToken cancellationToken);
}
