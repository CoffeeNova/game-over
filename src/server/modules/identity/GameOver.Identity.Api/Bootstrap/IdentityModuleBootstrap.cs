using GameOver.Identity.Api.Parents;
using GameOver.Identity.Api.Registration;
using GameOver.Identity.Api.Verification;
using GameOver.Identity.Application.Bootstrap;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Application.Verification;
using GameOver.Identity.Infrastructure.Bootstrap;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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
            services
                .AddValidation()
                .AddRegistrationOptions()
                .AddEmailVerificationOptions()
                .AddIdentityProviderOptions()
                .AddIdentityApplication()
                .AddIdentityInfrastructure()
                .AddParentAuthentication();

        private IServiceCollection AddIdentityProviderOptions()
        {
            services
                .AddOptions<IdentityProviderOptions>()
                .BindConfiguration(IdentityProviderOptions.SectionName)
                .ValidateOnStart();
            services.AddSingleton<IValidateOptions<IdentityProviderOptions>, IdentityProviderOptionsValidator>();
            return services;
        }

        private IServiceCollection AddEmailVerificationOptions()
        {
            services
                .AddOptions<EmailVerificationOptions>()
                .BindConfiguration(EmailVerificationOptions.SectionName)
                .ValidateOnStart();
            services.AddSingleton<IValidateOptions<EmailVerificationOptions>, EmailVerificationOptionsValidator>();
            return services;
        }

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
            var group = endpoints.MapGroup(ApiRoutePrefix);
            group.MapRegistrationEndpoints();
            group.MapParentEndpoints();
            endpoints.MapVerifyEmailEndpoints();
            return endpoints;
        }
    }

    extension(IApplicationBuilder app)
    {
        // Sets the security headers and the page culture before the endpoint renders; the culture is async-local, so an
        // endpoint or an endpoint filter could not pass it on to the result execution.
        public IApplicationBuilder UseIdentityPages() =>
            app.UseWhen(
                context => context.Request.Path.StartsWithSegments(VerifyEmailEndpoints.Route),
                pages =>
                {
                    pages.UseMiddleware<SecurityHeadersMiddleware>();
                    pages.UseRequestLocalization(PageLocalization.Options);
                }
            );
    }

    private static bool IsInRange(TimeSpan minimumResponseTime) =>
        minimumResponseTime >= TimeSpan.Zero && minimumResponseTime <= _longestMinimumResponseTime;
}
