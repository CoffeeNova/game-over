using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.Devices.Application.Accounts.UnmapRemovedChild;
using GameOver.Devices.Application.Pairing.CompensatePairings;
using GameOver.Families.Contracts.Children;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Application.Bootstrap;

public static class DevicesApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddDevicesApplication() =>
            services
                .AddScoped<IPairingCompensation, PairingCompensation>()
                .AddIntegrationEventHandler<ChildProfileRemoved, UnmapRemovedChildHandler>();
    }
}
