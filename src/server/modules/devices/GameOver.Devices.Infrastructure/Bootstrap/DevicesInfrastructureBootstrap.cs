using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Devices.ReportClient;
using GameOver.Devices.Domain.Devices;
using GameOver.Devices.Infrastructure.Data;
using GameOver.Devices.Infrastructure.Devices.ReportClient;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Infrastructure.Bootstrap;

public static class DevicesInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddDevicesInfrastructure()
        {
            services.AddModuleDbContext<DevicesDbContext>(DevicesDbContext.Schema, DevicesModule.Key);
            services.AddScoped<IRepository<Device>, EfRepository<Device, DevicesDbContext>>();
            services.AddScoped<IClientReportPersistence, ClientReportPersistence>();
            return services.AddScoped<IReadRepository<Device>, EfReadRepository<Device, DevicesDbContext>>();
        }
    }
}
