using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Usage.Application;
using GameOver.Usage.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Usage.Infrastructure.Bootstrap;

public static class UsageInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddUsageInfrastructure() =>
            services.AddModuleDbContext<UsageDbContext>(UsageDbContext.Schema, UsageModule.Key);
    }
}
