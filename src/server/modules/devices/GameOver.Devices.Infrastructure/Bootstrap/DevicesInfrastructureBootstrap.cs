using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Devices.Application;
using GameOver.Devices.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Infrastructure.Bootstrap;

public static class DevicesInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddDevicesInfrastructure() =>
            services.AddModuleDbContext<DevicesDbContext>(DevicesDbContext.Schema, DevicesModule.Key);
    }
}
