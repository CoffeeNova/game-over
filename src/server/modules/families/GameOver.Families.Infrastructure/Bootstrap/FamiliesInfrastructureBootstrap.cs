using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Families.Application;
using GameOver.Families.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Families.Infrastructure.Bootstrap;

public static class FamiliesInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddFamiliesInfrastructure() =>
            services.AddModuleDbContext<FamiliesDbContext>(FamiliesDbContext.Schema, FamiliesModule.Key);
    }
}
