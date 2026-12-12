using GameOver.Identity.Infrastructure.IdentityProvider;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

public static class IdentityProviderTestServices
{
    private static readonly string[] _clientNames =
    [
        IdentityProviderHttpClient.Name,
        IdentityProviderHttpClient.Management,
    ];

    extension(IServiceCollection services)
    {
        // Replaces the primary handler of both identity provider clients and removes the retry delay, so a retried
        // request does not slow a test down.
        public IServiceCollection UseIdentityProviderHandler(Func<HttpMessageHandler> handler)
        {
            foreach (var name in _clientNames)
            {
                services.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler(handler);
                services.PostConfigure<HttpStandardResilienceOptions>($"{name}-standard", options =>
                    options.Retry.Delay = TimeSpan.Zero
                );
            }
            return services;
        }
    }
}
