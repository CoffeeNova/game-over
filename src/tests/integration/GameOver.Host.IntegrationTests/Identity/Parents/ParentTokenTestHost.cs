using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Identity.Parents;

internal sealed class ParentTokenTestHost : TokenTestHost
{
    private ParentTokenTestHost(HostParts parts)
        : base(parts) { }

    public static async Task<ParentTokenTestHost> Create(TimeSpan? clockSkew = null) =>
        new(await Build(services => Configure(services, clockSkew), MapParentOnly));

    private static void Configure(IServiceCollection services, TimeSpan? clockSkew)
    {
        services.AddAuthorization();
        if (clockSkew is not { } skew)
            return;

        services.PostConfigure<JwtBearerOptions>(ParentPolicies.Scheme, options =>
            options.TokenValidationParameters.ClockSkew = skew
        );
    }
}

internal sealed record ParentTestResponse(Guid ParentId, bool EmailVerified, string? Login);
