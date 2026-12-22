using GameOver.BuildingBlocks.Api;
using GameOver.Devices.Api.Accounts;
using GameOver.Devices.Api.Devices;
using GameOver.Devices.Api.Pairing;
using GameOver.Devices.Api.RateLimiting;
using GameOver.Devices.Application.Bootstrap;
using GameOver.Devices.Application.Pairing;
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
        public IServiceCollection AddDevicesModule()
        {
            services
                .AddOptions<PairingOptions>()
                .BindConfiguration(PairingOptions.SectionName)
                .ValidateDataAnnotations()
                .ValidateOnStart();
            return services.AddValidation().AddDevicesApplication().AddDevicesInfrastructure().AddDeviceRateLimits();
        }
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapDevicesEndpoints()
        {
            endpoints.MapGroup(ApiRoutes.V1).MapDeviceEndpoints().MapPairingEndpoints().MapAccountEndpoints();
            return endpoints;
        }
    }
}
