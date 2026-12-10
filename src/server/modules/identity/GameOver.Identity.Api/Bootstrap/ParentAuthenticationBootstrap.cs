using GameOver.Identity.Api.Parents;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Contracts.Parents;
using GameOver.Identity.Infrastructure.Parents;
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
            services.AddAuthentication(ParentPolicies.Parent).AddJwtBearer(ParentPolicies.Parent, _ => { });
            services
                .AddOptions<JwtBearerOptions>(ParentPolicies.Parent)
                .Configure<IOptions<IdentityProviderOptions>, ProviderMetadata, IHttpClientFactory>(ConfigureBearer);
            services
                .AddAuthorizationBuilder()
                .AddPolicy(ParentPolicies.ParentToken, policy =>
                    policy.AddAuthenticationSchemes(ParentPolicies.Parent).RequireAuthenticatedUser()
                )
                .AddPolicy(ParentPolicies.Parent, policy =>
                    policy
                        .AddAuthenticationSchemes(ParentPolicies.Parent)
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
        ProviderMetadata metadata,
        IHttpClientFactory clients
    )
    {
        options.Authority = provider.Value.Authority.AbsoluteUri.TrimEnd('/');
        options.ConfigurationManager = metadata.Manager;
        options.Backchannel = clients.CreateClient(IdentityProviderHttpClient.Name);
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
