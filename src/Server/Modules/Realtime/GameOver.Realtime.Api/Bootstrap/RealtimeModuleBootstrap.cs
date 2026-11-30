using GameOver.Realtime.Application.Bootstrap;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Realtime.Api.Bootstrap;

/// <summary>
/// Registration entry point of the Realtime module, called by the host.
/// </summary>
public static class RealtimeModuleBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddRealtimeModule() => services.AddRealtimeApplication();
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapRealtimeEndpoints() => endpoints;
    }
}
