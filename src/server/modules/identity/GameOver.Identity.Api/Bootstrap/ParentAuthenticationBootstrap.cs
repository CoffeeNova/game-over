using GameOver.Identity.Api.Parents;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Contracts.Parents;
using GameOver.Identity.Infrastructure.IdentityProvider;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Identity.Api.Bootstrap;

internal static class ParentAuthenticationBootstrap
{
    private static readonly string[] _algorithms =
    [
        SecurityAlgorithms.RsaSha256,
        SecurityAlgorithms.RsaSha384,
        SecurityAlgorithms.RsaSha512,
        SecurityAlgorithms.RsaSsaPssSha256,
        SecurityAlgorithms.RsaSsaPssSha384,
        SecurityAlgorithms.RsaSsaPssSha512,
        SecurityAlgorithms.EcdsaSha256,
        SecurityAlgorithms.EcdsaSha384,
        SecurityAlgorithms.EcdsaSha512,
    ];

    extension(IServiceCollection services)
    {
        public IServiceCollection AddParentAuthentication()
        {
            services.AddScoped<ParentTokenEvents>();
            services.AddAuthentication(ParentPolicies.Scheme).AddJwtBearer(ParentPolicies.Scheme, _ => { });
            services
                .AddOptions<JwtBearerOptions>(ParentPolicies.Scheme)
                .Configure<IOptions<IdentityProviderOptions>, IProviderMetadata>(ConfigureBearer);
            services
                .AddAuthorizationBuilder()
                .AddPolicy(ParentPolicies.ParentToken, policy =>
                    policy.AddAuthenticationSchemes(ParentPolicies.Scheme).RequireAuthenticatedUser()
                )
                .AddPolicy(ParentPolicies.ParentAccount, policy =>
                    policy
                        .AddAuthenticationSchemes(ParentPolicies.Scheme)
                        .RequireAuthenticatedUser()
                        .RequireClaim(ParentClaims.ParentId)
                );
            services.AddSingleton<IAuthorizationMiddlewareResultHandler, ParentAuthorizationResultHandler>();
            return services;
        }
    }

    private static void ConfigureBearer(
        JwtBearerOptions options,
        IOptions<IdentityProviderOptions> provider,
        IProviderMetadata metadata
    )
    {
        options.ConfigurationManager = metadata.Manager;
        options.MapInboundClaims = false;
        options.EventsType = typeof(ParentTokenEvents);
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidAudience = provider.Value.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            ValidAlgorithms = _algorithms,
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    }
}
