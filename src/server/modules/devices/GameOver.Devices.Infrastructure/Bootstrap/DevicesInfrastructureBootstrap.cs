using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Data;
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
    private const string PairingDeviceIndex = "ix_pairings_device_id";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddDevicesInfrastructure()
        {
            services.AddModuleDbContext<DevicesDbContext>(DevicesDbContext.Schema, DevicesModule.Key);
            services.AddScoped<IRepository<Device>, EfRepository<Device, DevicesDbContext>>();
            services.AddScoped<IClientVersionWrites, ClientVersionWrites>();
            services.AddScoped<IRepository<DeviceAccount>, EfRepository<DeviceAccount, DevicesDbContext>>();
            services.AddScoped<IReadRepository<DeviceAccount>, EfReadRepository<DeviceAccount, DevicesDbContext>>();
            services.AddScoped<IDeviceAccountsLock, AdvisoryDeviceAccountsLock>();
            services.AddScoped<IRepository<PairingRequest>, EfRepository<PairingRequest, DevicesDbContext>>();
            services.AddScoped<IReadRepository<PairingRequest>, EfReadRepository<PairingRequest, DevicesDbContext>>();
            services.AddSingleton<IUserCodeGenerator, RandomUserCodeGenerator>();
            services.AddModuleCommits<DevicesDbContext>(DevicesModule.Key, PairingDeviceIndex);
            services.AddScoped<ICleanupJob, ExpiredPairingsCleanupJob>();
            services.AddScoped<ICleanupJob, RemovedAccountsCleanupJob>();
            return services.AddScoped<IReadRepository<Device>, EfReadRepository<Device, DevicesDbContext>>();
        }
    }
}
