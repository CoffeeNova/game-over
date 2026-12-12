using GameOver.Identity.Application.Parents;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace GameOver.Identity.Infrastructure.Parents;

public sealed class ProviderMetadata
{
    public ProviderMetadata(
        IOptions<IdentityProviderOptions> options,
        IHttpClientFactory clients,
        IHostEnvironment environment
    )
    {
        var authority = options.Value.Authority.AbsoluteUri.TrimEnd('/');
        RequireHttps = !environment.IsDevelopment() && !environment.IsEnvironment("Testing");
        var documentRetriever = new HttpDocumentRetriever(clients.CreateClient(IdentityProviderHttpClient.Name))
        {
            RequireHttps = RequireHttps,
        };
        Manager = new ConfigurationManager<OpenIdConnectConfiguration>(
            $"{authority}/.well-known/openid-configuration",
            new OpenIdConnectConfigurationRetriever(),
            documentRetriever
        );
    }

    public IConfigurationManager<OpenIdConnectConfiguration> Manager { get; }

    internal bool RequireHttps { get; }
}
