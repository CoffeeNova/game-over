using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Families.Application;
using GameOver.Families.Application.Callers;
using GameOver.Families.Application.Families;
using GameOver.Families.Domain.Children;
using GameOver.Families.Domain.Families;
using GameOver.Families.Infrastructure.Data;
using GameOver.Families.Infrastructure.Families;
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
            services.AddScoped<IRepository<Family>, EfRepository<Family, FamiliesDbContext>>();
            services.AddScoped<IReadRepository<Family>, EfReadRepository<Family, FamiliesDbContext>>();
            services.AddScoped<IRepository<ChildProfile>, EfRepository<ChildProfile, FamiliesDbContext>>();
            services.AddScoped<IReadRepository<ChildProfile>, EfReadRepository<ChildProfile, FamiliesDbContext>>();
            services.AddScoped<IFamilyCreationLock, AdvisoryFamilyCreationLock>();
            return services.AddScoped<IFamilyMemberships, FamilyMemberships>();
        }
    }
}
