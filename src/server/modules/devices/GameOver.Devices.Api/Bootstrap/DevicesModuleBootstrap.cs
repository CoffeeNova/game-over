using System.Threading.RateLimiting;
using GameOver.BuildingBlocks.Api;
using GameOver.Devices.Api.Devices;
using GameOver.Devices.Api.Pairing;
using GameOver.Devices.Api.RateLimiting;
using GameOver.Devices.Application.Bootstrap;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Api.Bootstrap;

/// <summary>
/// Registration entry point of the Devices module, called by the host.
/// </summary>
public static class DevicesModuleBootstrap
{
    /// <summary>Returns the container-owned poll limiters in acquisition order for the host to compose.</summary>
    public static (
        PartitionedRateLimiter<HttpContext> Network,
        PartitionedRateLimiter<HttpContext> PairingId
    ) GetPairingPollLimiters(IServiceProvider services) => DeviceRateLimits.GetPollLimiters(services);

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
            endpoints.MapGroup(ApiRoutes.V1).MapDeviceEndpoints().MapPairingEndpoints();
            return endpoints;
        }
    }
}
