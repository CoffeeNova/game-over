using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Families.Application;
using GameOver.Families.Application.Callers;
using GameOver.Families.Infrastructure.Data;
using GameOver.Families.Infrastructure.Members;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Families.Infrastructure.Bootstrap;

public static class FamiliesInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddFamiliesInfrastructure()
        {
            services.AddModuleDbContext<FamiliesDbContext>(FamiliesDbContext.Schema, FamiliesModule.Key);
            return services.AddScoped<IFamilyMemberships, FamilyMemberships>();
        }
    }
}
