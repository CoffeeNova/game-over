using GameOver.Identity.Application.Bootstrap;
using GameOver.Identity.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Identity.Api.Bootstrap;

/// <summary>
/// Registration entry point of the Identity module, called by the host.
/// </summary>
public static class IdentityModuleBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddIdentityModule() => services.AddIdentityApplication().AddIdentityInfrastructure();
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapIdentityEndpoints() => endpoints;
    }
}
