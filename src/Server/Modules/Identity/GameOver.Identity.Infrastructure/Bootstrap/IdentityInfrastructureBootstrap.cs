using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Identity.Application;
using GameOver.Identity.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Identity.Infrastructure.Bootstrap;

public static class IdentityInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddIdentityInfrastructure() =>
            services.AddModuleDbContext<IdentityDbContext>(IdentityDbContext.Schema, IdentityModule.Key);
    }
}
