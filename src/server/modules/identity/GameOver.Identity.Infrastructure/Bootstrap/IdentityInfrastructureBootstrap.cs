using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using GameOver.Identity.Application;
using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Application.Parents.IdentifyParent;
using GameOver.Identity.Application.Parents.Provider;
using GameOver.Identity.Domain.Verification;
using GameOver.Identity.Infrastructure.Accounts;
using GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;
using GameOver.Identity.Infrastructure.Parents;
using GameOver.Identity.Infrastructure.Persistence;
using GameOver.Identity.Infrastructure.Verification;
using Microsoft.AspNetCore.Identity;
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
            services
                .AddIdentityCore<ParentUser>(Configure)
                .AddEntityFrameworkStores<IdentityDbContext>()
                .AddUserStore<UnitOfWorkUserStore>()
                .AddPasswordValidator<PolicyPasswordValidator>();
            services.AddScoped<IParentAccounts, ParentAccounts>();
            services.AddScoped<IParentLogins, ParentLogins>();
            services.AddScoped<IAccountLock, AdvisoryAccountLock>();
            services.AddScoped<ICleanupJob, IdentityCleanupJob>();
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
            AddRepositories(services);
            return services;
        }
    }

    private static void AddRepositories(IServiceCollection services)
    {
        services.AddScoped<IRepository<PendingRegistration>, EfRepository<PendingRegistration, IdentityDbContext>>();
        services.AddScoped<
            IReadRepository<PendingRegistration>,
            EfReadRepository<PendingRegistration, IdentityDbContext>
        >();
        services.AddScoped<IRepository<SentEmail>, EfRepository<SentEmail, IdentityDbContext>>();
        services.AddScoped<IReadRepository<SentEmail>, EfReadRepository<SentEmail, IdentityDbContext>>();
    }

    // The product's own validator holds the password rules. Identity's default PasswordValidator still runs, so these
    // options make it permissive.
    private static void Configure(IdentityOptions options)
    {
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredLength = 0;
        options.Password.RequiredUniqueChars = 1;
        options.User.RequireUniqueEmail = true;
        options.User.AllowedUserNameCharacters = string.Empty;
    }
}
