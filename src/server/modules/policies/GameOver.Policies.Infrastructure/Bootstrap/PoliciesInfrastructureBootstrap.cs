using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Policies.Application;
using GameOver.Policies.Domain.Limits;
using GameOver.Policies.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Policies.Infrastructure.Bootstrap;

public static class PoliciesInfrastructureBootstrap
{
    private const string PolicyIndex = "ix_child_policies_child_id";
    private const string VersionIndex = "ix_child_policy_versions_child_id_version";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddPoliciesInfrastructure()
        {
            services.AddModuleDbContext<PoliciesDbContext>(PoliciesDbContext.Schema, PoliciesModule.Key);
            services.AddScoped<IRepository<ChildPolicy>, EfRepository<ChildPolicy, PoliciesDbContext>>();
            services.AddScoped<IReadRepository<ChildPolicy>, EfReadRepository<ChildPolicy, PoliciesDbContext>>();
            services.AddScoped<IRepository<ChildPolicyVersion>, EfRepository<ChildPolicyVersion, PoliciesDbContext>>();
            return services.AddModuleCommits<PoliciesDbContext>(PoliciesModule.Key, PolicyIndex, VersionIndex);
        }
    }
}
