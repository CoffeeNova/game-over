using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using GameOver.Identity.Application;
using GameOver.Identity.Application.Devices;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Application.Parents.IdentifyParent;
using GameOver.Identity.Domain.Devices;
using GameOver.Identity.Domain.Parents;
using GameOver.Identity.Infrastructure.Devices;
using GameOver.Identity.Infrastructure.IdentityProvider;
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
            services.AddScoped<IRepository<DeviceIdentity>, EfRepository<DeviceIdentity, IdentityDbContext>>();
            services.AddScoped<IReadRepository<DeviceIdentity>, EfReadRepository<DeviceIdentity, IdentityDbContext>>();
            services.AddScoped<IDeviceIdentityLock, AdvisoryDeviceIdentityLock>();
            services.AddTransient<BackchannelHandler>();
            services
                .AddApiClient(IdentityProviderHttpClient.Name, options =>
                {
                    options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(10);
                    options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(3);
                })
                .AddHttpMessageHandler<BackchannelHandler>();
            services.AddApiClient(IdentityProviderHttpClient.Management).AddHttpMessageHandler<BackchannelHandler>();
            services.AddHybridCache();
            services.AddSingleton<IProviderMetadata, ProviderMetadata>();
            services.AddSingleton<IProviderAvailability, ProviderAvailability>();
            services.AddSingleton<IValidateOptions<IdentityProviderOptions>, IdentityProviderOptionsValidator>();
            services.AddSingleton<IUserInfoClient, OidcUserInfoClient>();
            services.AddSingleton<IValidateOptions<IdentityProviderOptions>, ZitadelKeyValidator>();
            services.AddSingleton<IZitadelManagementTokens, ZitadelManagementTokens>();
            services.AddSingleton<IZitadelClient, ZitadelClient>();
            services.AddSingleton<IIdentityProviderAccounts, ZitadelAccounts>();
            services.AddSingleton<IZitadelMachineUsers, ZitadelMachineUsers>();
            services.AddSingleton<IMachineIdentities, ZitadelMachineIdentities>();
            return services;
        }
    }
}
