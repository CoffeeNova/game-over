using GameOver.Windows.Application.Server;
using GameOver.Windows.Infrastructure.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.Infrastructure.Bootstrap;

public static class WindowsInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddWindowsInfrastructure(IConfiguration configuration, ServerAddressPolicy policy)
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<IValidateOptions<ServerOptions>>(new ServerOptionsValidator(policy));
            services
                .AddOptions<ServerOptions>()
                .Bind(configuration.GetSection(ServerOptions.SectionName))
                .ValidateOnStart();
            services.AddSingleton<ServerHttpLogger>();
            services
                .AddHttpClient(
                    ServerHttpClient.Name,
                    (provider, client) =>
                    {
                        client.BaseAddress = new Uri(
                            provider.GetRequiredService<IOptions<ServerOptions>>().Value.BaseUrl!,
                            UriKind.Absolute
                        );
                        client.Timeout = ServerHttpClient.Timeout;
                    }
                )
                .RemoveAllLoggers()
                .AddLogger<ServerHttpLogger>(wrapHandlersPipeline: false);
            services.AddSingleton<IServerReachability, ServerReachability>();
            return services;
        }
    }
}
