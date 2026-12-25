using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.Devices.Application.Accounts;
using GameOver.Devices.Application.Accounts.UnmapRemovedChild;
using GameOver.Devices.Application.Pairing.CompensatePairings;
using GameOver.Devices.Contracts.Accounts;
using GameOver.Devices.Domain.Accounts;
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
                .AddScoped<IChildDevices, ChildDevices>()
                .AddIntegrationEvent<AccountUnmappedDomainEvent, ChildAccountUnmapped>(
                    "devices.child-account-unmapped",
                    unmapped => new ChildAccountUnmapped(unmapped.FamilyId, unmapped.DeviceId, unmapped.ChildId)
                )
                .AddIntegrationEventHandler<ChildProfileRemoved, UnmapRemovedChildHandler>();
    }
}
