using GameOver.Identity.Api.Authentication;
using GameOver.Identity.Api.Parents;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Contracts.Parents;
using GameOver.Identity.Infrastructure.IdentityProvider;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Api.Bootstrap;

internal static class ParentAuthenticationBootstrap
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddParentAuthentication()
        {
            services.AddScoped<ParentTokenEvents>();
            services.AddAuthentication().AddJwtBearer(ParentPolicies.Scheme, _ => { });
            services
                .AddOptions<JwtBearerOptions>(ParentPolicies.Scheme)
                .Configure<IOptions<IdentityProviderOptions>, IProviderMetadata>(ConfigureBearer);
            services
                .AddAuthorizationBuilder()
                .AddPolicy(ParentPolicies.ParentToken, policy =>
                    policy
                        .AddAuthenticationSchemes(ParentPolicies.Scheme)
                        .AddRequirements(new CallerIdentityRequirement(ParentClaims.IdentityType))
                )
                .AddPolicy(ParentPolicies.ParentAccount, policy =>
                    policy
                        .AddAuthenticationSchemes(ParentPolicies.Scheme)
                        .AddRequirements(new CallerIdentityRequirement(ParentClaims.IdentityType))
                        .RequireClaim(ParentClaims.ParentId)
                )
                .AddPolicy(ParentPolicies.VerifiedParent, policy =>
                    policy
                        .AddAuthenticationSchemes(ParentPolicies.Scheme)
                        .AddRequirements(new CallerIdentityRequirement(ParentClaims.IdentityType))
                        .RequireClaim(ParentClaims.ParentId)
                        .RequireClaim(ParentClaims.EmailVerified, "true")
                );
            services.AddSingleton<IAuthorizationMiddlewareResultHandler, ParentAuthorizationResultHandler>();
            return services;
        }
    }

    private static void ConfigureBearer(
        JwtBearerOptions options,
        IOptions<IdentityProviderOptions> provider,
        IProviderMetadata metadata
    ) => BearerValidation.Configure(options, metadata.Manager, provider.Value.Audience, typeof(ParentTokenEvents));
}
