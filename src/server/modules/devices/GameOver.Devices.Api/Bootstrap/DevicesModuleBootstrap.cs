using GameOver.Devices.Api.RateLimiting;
using GameOver.Devices.Application.Bootstrap;
using GameOver.Devices.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Api.Bootstrap;

/// <summary>
/// Registration entry point of the Devices module, called by the host.
/// </summary>
public static class DevicesModuleBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddDevicesModule() =>
            services.AddDevicesApplication().AddDevicesInfrastructure().AddDeviceRateLimits();
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapDevicesEndpoints() => endpoints;
    }
}
