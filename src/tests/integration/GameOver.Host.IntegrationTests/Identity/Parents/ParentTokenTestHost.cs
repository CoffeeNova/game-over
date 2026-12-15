using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

internal sealed class ParentTokenTestHost : TokenTestHost
{
    private ParentTokenTestHost(HostParts parts)
        : base(parts) { }

    public static async Task<ParentTokenTestHost> Create(
        TimeSpan? clockSkew = null,
        Action<IServiceCollection>? configure = null
    ) => new(await Build(services => Configure(services, clockSkew, configure), MapProbes));

    private static void MapProbes(IEndpointRouteBuilder endpoints)
    {
        MapParentOnly(endpoints);
        MapVerifiedParentOnly(endpoints);
    }

    private static void Configure(
        IServiceCollection services,
        TimeSpan? clockSkew,
        Action<IServiceCollection>? configure
    )
    {
        services.AddAuthorization();
        if (clockSkew is { } skew)
        {
            services.PostConfigure<JwtBearerOptions>(ParentPolicies.Scheme, options =>
                options.TokenValidationParameters.ClockSkew = skew
            );
        }

        configure?.Invoke(services);
    }
}

internal sealed record ParentTestResponse(Guid ParentId, bool EmailVerified, string? Login);
