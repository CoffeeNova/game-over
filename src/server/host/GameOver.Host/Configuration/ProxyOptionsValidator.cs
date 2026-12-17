using System.Net;
using Microsoft.Extensions.Options;

namespace GameOver.Host.Configuration;

internal sealed class ProxyOptionsValidator : IValidateOptions<ProxyOptions>
{
    public ValidateOptionsResult Validate(string? name, ProxyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.TrustedNetworks.All(network => IPNetwork.TryParse(network, out _))
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("Proxy:TrustedNetworks must contain valid CIDR ranges.");
    }
}
