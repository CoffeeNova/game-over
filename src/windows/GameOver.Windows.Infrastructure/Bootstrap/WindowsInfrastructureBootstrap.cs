using GameOver.Windows.Application.Server;
using GameOver.Windows.Infrastructure.Http;
using GameOver.Windows.Infrastructure.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.Infrastructure.Bootstrap;

public static class WindowsInfrastructureBootstrap
{
    private static readonly TimeSpan _apiTimeout = TimeSpan.FromSeconds(30);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddWindowsInfrastructure()
        {
            services.TryAddSingleton(TimeProvider.System);
            services
                .AddApiClient(ServerHttpClient.Name)
                .ConfigureHttpClient(
                    (provider, client) =>
                        client.BaseAddress = new Uri(
                            provider.GetRequiredService<IOptions<ServerOptions>>().Value.BaseUrl!,
                            UriKind.Absolute
                        )
                );
            services.AddSingleton<IServerReachability, ServerReachability>();
            return services;
        }

        internal IHttpClientBuilder AddApiClient(string name)
        {
            services.TryAddSingleton<ApiHttpLogger>();
            services.AddKeyedSingleton<IApiClient>(name, (provider, _) =>
                new ApiClient(provider.GetRequiredService<IHttpClientFactory>(), name)
            );
            return services
                .AddHttpClient(name, client => client.Timeout = _apiTimeout)
                .RemoveAllLoggers()
                .AddLogger<ApiHttpLogger>(wrapHandlersPipeline: false);
        }
    }
}
