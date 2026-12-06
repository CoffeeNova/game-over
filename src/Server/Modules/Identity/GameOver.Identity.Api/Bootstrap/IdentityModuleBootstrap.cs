using GameOver.Identity.Api.Registration;
using GameOver.Identity.Application.Bootstrap;
using GameOver.Identity.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Identity.Api.Bootstrap;

/// <summary>
/// Registration entry point of the Identity module, called by the host.
/// </summary>
public static class IdentityModuleBootstrap
{
    private const string ApiRoutePrefix = "/api/v1";

    private static readonly TimeSpan _longestMinimumResponseTime = TimeSpan.FromSeconds(5);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddIdentityModule() =>
            services.AddValidation().AddRegistrationOptions().AddIdentityApplication().AddIdentityInfrastructure();

        private IServiceCollection AddRegistrationOptions()
        {
            services
                .AddOptions<RegistrationOptions>()
                .BindConfiguration(RegistrationOptions.SectionName)
                .Validate(
                    options => IsInRange(options.MinimumResponseTime),
                    $"{RegistrationOptions.SectionName}:{nameof(RegistrationOptions.MinimumResponseTime)} must be "
                        + $"between zero and {_longestMinimumResponseTime}."
                )
                .ValidateOnStart();
            return services;
        }
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapIdentityEndpoints()
        {
            endpoints.MapGroup(ApiRoutePrefix).MapRegistrationEndpoints();
            return endpoints;
        }
    }

    private static bool IsInRange(TimeSpan minimumResponseTime) =>
        minimumResponseTime >= TimeSpan.Zero && minimumResponseTime <= _longestMinimumResponseTime;
}
