using GameOver.Families.Application.Bootstrap;
using GameOver.Families.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Families.Api.Bootstrap;

/// <summary>
/// Registration entry point of the Families module, called by the host.
/// </summary>
public static class FamiliesModuleBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddFamiliesModule() => services.AddFamiliesApplication().AddFamiliesInfrastructure();
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapFamiliesEndpoints() => endpoints;
    }
}
