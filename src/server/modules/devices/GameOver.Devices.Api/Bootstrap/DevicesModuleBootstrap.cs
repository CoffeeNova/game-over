using GameOver.BuildingBlocks.Api;
using GameOver.Devices.Api.Devices;
using GameOver.Devices.Api.RateLimiting;
using GameOver.Devices.Application.Bootstrap;
using GameOver.Devices.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Builder;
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
            services.AddValidation().AddDevicesApplication().AddDevicesInfrastructure().AddDeviceRateLimits();
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapDevicesEndpoints()
        {
            endpoints.MapGroup(ApiRoutes.V1).MapDeviceEndpoints();
            return endpoints;
        }
    }
}
