using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Policies.Application;
using GameOver.Policies.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Policies.Infrastructure.Bootstrap;

public static class PoliciesInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddPoliciesInfrastructure() =>
            services.AddModuleDbContext<PoliciesDbContext>(PoliciesDbContext.Schema, PoliciesModule.Key);
    }
}
