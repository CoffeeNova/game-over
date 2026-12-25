using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Accounts;
using GameOver.Devices.Application.Devices.ReportClient;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;
using GameOver.Devices.Domain.Pairing;
using GameOver.Devices.Infrastructure.Accounts;
using GameOver.Devices.Infrastructure.Data;
using GameOver.Devices.Infrastructure.Devices.ReportClient;
using GameOver.Devices.Infrastructure.Pairing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Infrastructure.Bootstrap;

public static class DevicesInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddDevicesInfrastructure()
        {
            services.AddModuleDbContext<DevicesDbContext>(DevicesDbContext.Schema, DevicesModule.Key);
            services.AddRepositories<Device, DevicesDbContext>();
            services.AddScoped<IClientVersionWrites, ClientVersionWrites>();
            services.AddRepositories<DeviceAccount, DevicesDbContext>();
            services.AddScoped<IDeviceAccountsLock, AdvisoryDeviceAccountsLock>();
            services.AddRepositories<PairingRequest, DevicesDbContext>();
            services.AddSingleton<IUserCodeGenerator, RandomUserCodeGenerator>();
            services.AddModuleCommits<DevicesDbContext>(DevicesModule.Key);
            services.AddScoped<ICleanupJob, ExpiredPairingsCleanupJob>();
            services.AddScoped<ICleanupJob, RemovedAccountsCleanupJob>();
            return services;
        }
    }
}
