using GameOver.Usage.Application.Bootstrap;
using GameOver.Usage.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Usage.Api.Bootstrap;

/// <summary>
/// Registration entry point of the Usage module, called by the host.
/// </summary>
public static class UsageModuleBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddUsageModule() => services.AddUsageApplication().AddUsageInfrastructure();
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapUsageEndpoints() => endpoints;
    }
}
