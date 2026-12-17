using GameOver.Devices.Application.Pairing.StartPairing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Application.Bootstrap;

public static class DevicesApplicationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddDevicesApplication() => services.AddScoped<IStartPairing, StartPairing>();
    }
}
