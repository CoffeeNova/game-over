using GameOver.Policies.Application.Bootstrap;
using GameOver.Policies.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Policies.Api.Bootstrap;

/// <summary>
/// Registration entry point of the Policies module, called by the host.
/// </summary>
public static class PoliciesModuleBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddPoliciesModule() => services.AddPoliciesApplication().AddPoliciesInfrastructure();
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapPoliciesEndpoints() => endpoints;
    }
}
