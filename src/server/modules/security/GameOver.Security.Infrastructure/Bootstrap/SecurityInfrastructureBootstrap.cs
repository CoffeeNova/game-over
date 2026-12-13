using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Security.Application;
using GameOver.Security.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Security.Infrastructure.Bootstrap;

public static class SecurityInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSecurityInfrastructure() =>
            services.AddModuleDbContext<SecurityDbContext>(SecurityDbContext.Schema, SecurityModule.Key);
    }
}
