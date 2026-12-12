using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace GameOver.Identity.Infrastructure.IdentityProvider;

public interface IProviderMetadata
{
    IConfigurationManager<OpenIdConnectConfiguration> Manager { get; }

    bool RequireHttps { get; }
}
