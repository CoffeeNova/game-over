using GameOver.Web.Host.Configuration;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;

namespace GameOver.Web.Host.Provider;

// The OpenIdConnect handler throws when it needs the provider's addresses and cannot load them. Loading them through
// its own configuration manager first turns that into an expected outcome.
internal sealed class ProviderDiscovery : IProviderDiscovery
{
    private readonly IOptionsMonitor<OpenIdConnectOptions> _options;
    private readonly ILogger<ProviderDiscovery> _logger;

    public ProviderDiscovery(IOptionsMonitor<OpenIdConnectOptions> options, ILogger<ProviderDiscovery> logger)
    {
        _options = options;
        _logger = logger;
    }

    public async Task<bool> IsAvailable(CancellationToken cancellationToken)
    {
        var options = _options.Get(AuthenticationSchemes.OpenIdConnect);
        try
        {
            await options.ConfigurationManager!.GetConfigurationAsync(cancellationToken);
            return true;
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogWarning(exception, "The discovery document of the identity provider is not available.");
            return false;
        }
    }
}
