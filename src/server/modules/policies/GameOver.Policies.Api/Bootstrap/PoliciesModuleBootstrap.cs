using GameOver.BuildingBlocks.Api;
using GameOver.Policies.Api.Limits;
using GameOver.Policies.Application.Bootstrap;
using GameOver.Policies.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Builder;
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
        public IServiceCollection AddPoliciesModule() =>
            services.AddValidation().AddPoliciesApplication().AddPoliciesInfrastructure();
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapPoliciesEndpoints()
        {
            endpoints.MapGroup(ApiRoutes.V1).MapPolicyEndpoints();
            return endpoints;
        }
    }
}
