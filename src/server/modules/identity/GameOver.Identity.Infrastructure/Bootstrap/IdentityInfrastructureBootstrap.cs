using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Identity.Application;
using GameOver.Identity.Application.Accounts;
using GameOver.Identity.Infrastructure.Accounts;
using GameOver.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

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
            return services;
        }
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
