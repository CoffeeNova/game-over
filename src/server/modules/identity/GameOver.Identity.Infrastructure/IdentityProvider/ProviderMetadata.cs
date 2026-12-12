using GameOver.Identity.Application.IdentityProvider;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace GameOver.Identity.Infrastructure.IdentityProvider;

internal sealed class ProviderMetadata : IProviderMetadata
{
    public ProviderMetadata(
        IOptions<IdentityProviderOptions> options,
        IHttpClientFactory clients,
        IHostEnvironment environment
    )
    {
        RequireHttps = !environment.AllowsHttp();
        var documentRetriever = new HttpDocumentRetriever(clients.CreateClient(IdentityProviderHttpClient.Name))
        {
            RequireHttps = RequireHttps,
        };
        Manager = new ConfigurationManager<OpenIdConnectConfiguration>(
            $"{options.Value.Issuer}/.well-known/openid-configuration",
            new OpenIdConnectConfigurationRetriever(),
            documentRetriever
        );
    }

    public IConfigurationManager<OpenIdConnectConfiguration> Manager { get; }

    public bool RequireHttps { get; }
}
