using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Policies.Application;
using GameOver.Policies.Application.Limits;
using GameOver.Policies.Domain.Limits;
using GameOver.Policies.Infrastructure.Data;
using GameOver.Policies.Infrastructure.Limits;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Policies.Infrastructure.Bootstrap;

public static class PoliciesInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddPoliciesInfrastructure()
        {
            services.AddModuleDbContext<PoliciesDbContext>(PoliciesDbContext.Schema, PoliciesModule.Key);
            services.AddScoped<IRepository<ChildPolicy>, EfRepository<ChildPolicy, PoliciesDbContext>>();
            services.AddScoped<IReadRepository<ChildPolicy>, EfReadRepository<ChildPolicy, PoliciesDbContext>>();
            services.AddScoped<IRepository<ChildPolicyVersion>, EfRepository<ChildPolicyVersion, PoliciesDbContext>>();
            services.AddScoped<
                IReadRepository<ChildPolicyVersion>,
                EfReadRepository<ChildPolicyVersion, PoliciesDbContext>
            >();
            return services.AddScoped<IPolicyCommits, PolicyCommits>();
        }
    }
}
