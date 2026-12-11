using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using GameOver.Identity.Application;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Application.Parents.IdentifyParent;
using GameOver.Identity.Application.Parents.Provider;
using GameOver.Identity.Domain.Parents;
using GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;
using GameOver.Identity.Infrastructure.Parents;
using GameOver.Identity.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Infrastructure.Bootstrap;

public static class IdentityInfrastructureBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddIdentityInfrastructure()
        {
            services.AddModuleDbContext<IdentityDbContext>(IdentityDbContext.Schema, IdentityModule.Key);
            services.AddScoped<IRepository<Parent>, EfRepository<Parent, IdentityDbContext>>();
            services.AddScoped<IReadRepository<Parent>, EfReadRepository<Parent, IdentityDbContext>>();
            services.AddScoped<IParentLock, AdvisoryParentLock>();
            services.AddTransient<BackchannelHandler>();
            services
                .AddHttpClient(IdentityProviderHttpClient.Name)
                .AddHttpMessageHandler<BackchannelHandler>()
                .RemoveAllLoggers();
            services.AddMemoryCache();
            services.AddSingleton<ProviderMetadata>();
            services.AddSingleton<IUserInfoClient, OidcUserInfoClient>();
            services.AddSingleton<IValidateOptions<IdentityProviderOptions>, ZitadelKeyValidator>();
            services.AddSingleton<ZitadelManagementTokens>();
            services.AddSingleton<IIdentityProviderAccounts, ZitadelAccounts>();
            return services;
        }
    }
}
