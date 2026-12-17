using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Devices.ReportClient;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Application.Pairing.Compensation;
using GameOver.Devices.Application.Pairing.StartPairing;
using GameOver.Devices.Domain.Devices;
using GameOver.Devices.Infrastructure.Data;
using GameOver.Devices.Infrastructure.Devices.ReportClient;
using GameOver.Devices.Infrastructure.Pairing;
using Microsoft.Extensions.DependencyInjection;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Infrastructure.Bootstrap;

public static class DevicesInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddDevicesInfrastructure()
        {
            services.AddModuleDbContext<DevicesDbContext>(DevicesDbContext.Schema, DevicesModule.Key);
            services.AddScoped<IRepository<Device>, EfRepository<Device, DevicesDbContext>>();
            services.AddScoped<IClientVersionWrites, ClientVersionWrites>();
            services.AddScoped<IRepository<PairingAggregate>, EfRepository<PairingAggregate, DevicesDbContext>>();
            services.AddScoped<
                IReadRepository<PairingAggregate>,
                EfReadRepository<PairingAggregate, DevicesDbContext>
            >();
            services.AddSingleton<IUserCodeGenerator, RandomUserCodeGenerator>();
            services.AddScoped<IStartPairingAttempt, StartPairingAttempt>();
            services.AddScoped<IPairingCompensationAttempts, PairingCompensationAttempts>();
            services.AddScoped<ICleanupJob, ExpiredPairingsCleanupJob>();
            return services.AddScoped<IReadRepository<Device>, EfReadRepository<Device, DevicesDbContext>>();
        }
    }
}
