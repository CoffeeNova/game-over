using GameOver.Windows.Application.Server;
using GameOver.Windows.Infrastructure.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.Infrastructure.Bootstrap;

public static class WindowsInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddWindowsInfrastructure()
        {
            services.TryAddSingleton(TimeProvider.System);
            AddServerConnection(services);
            services.AddSingleton<IServerReachability, ServerReachability>();
            return services;
        }
    }

    private static void AddServerConnection(IServiceCollection services)
    {
        services.AddSingleton<ServerHttpLogger>();
        services
            .AddHttpClient(ServerHttpClient.Name, (provider, client) =>
            {
                client.BaseAddress = new Uri(
                    provider.GetRequiredService<IOptions<ServerOptions>>().Value.BaseUrl!,
                    UriKind.Absolute
                );
                client.Timeout = ServerHttpClient.Timeout;
            })
            .RemoveAllLoggers()
            .AddLogger<ServerHttpLogger>(wrapHandlersPipeline: false);
    }
}
