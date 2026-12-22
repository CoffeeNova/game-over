using GameOver.Windows.Application.Credentials;
using GameOver.Windows.Application.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.Application.Bootstrap;

public static class WindowsApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddWindowsApplication(IConfiguration configuration, ServerAddressPolicy policy)
        {
            services.AddSingleton<IValidateOptions<ServerOptions>>(new ServerOptionsValidator(policy));
            services
                .AddOptions<ServerOptions>()
                .Bind(configuration.GetSection(ServerOptions.SectionName))
                .ValidateOnStart();
            services.AddSingleton<ICredentialProtection, CredentialProtection>();
            services.AddScoped<IDeviceCredentials, DeviceCredentials>();
            return services;
        }
    }
}
