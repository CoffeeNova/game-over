using GameOver.Devices.Application.Pairing.CompensatePairings;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Application.Bootstrap;

public static class DevicesApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddDevicesApplication() =>
            services.AddScoped<IPairingCompensation, PairingCompensation>();
    }
}
