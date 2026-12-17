using GameOver.Identity.Application.Devices;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Identity.Application.Bootstrap;

public static class IdentityApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddIdentityApplication()
        {
            services.AddScoped<IDeviceIdentities, DeviceIdentities>();
            services.AddSingleton<IDevicePublicKeys, DevicePublicKeys>();
            services.AddScoped<IParentProfiles, ParentProfiles>();
            return services;
        }
    }
}
