using GameOver.Families.Api.Callers;
using GameOver.Families.Api.Families;
using GameOver.Families.Application.Bootstrap;
using GameOver.Families.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Families.Api.Bootstrap;

/// <summary>
/// Registration entry point of the Families module, called by the host.
/// </summary>
public static class FamiliesModuleBootstrap
{
    private const string ApiRoutePrefix = "/api/v1";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddFamiliesModule() =>
            services.AddValidation().AddFamiliesApplication().AddFamiliesInfrastructure();
    }

    extension(IApplicationBuilder app)
    {
        // Call right after UseAuthorization.
        public IApplicationBuilder UseFamilyScope() => app.UseMiddleware<FamilyScopeMiddleware>();
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapFamiliesEndpoints()
        {
            endpoints.MapGroup(ApiRoutePrefix).MapFamilyEndpoints();
            return endpoints;
        }
    }
}
