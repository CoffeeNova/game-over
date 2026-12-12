using GameOver.Identity.Api.Pages;
using GameOver.Identity.Api.Parents;
using GameOver.Identity.Application.Bootstrap;
using GameOver.Identity.Application.Parents;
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

    extension(IServiceCollection services)
    {
        public IServiceCollection AddIdentityModule() =>
            services
                .AddValidation()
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
    }

    extension(IEndpointRouteBuilder endpoints)
    {
        public IEndpointRouteBuilder MapIdentityEndpoints()
        {
            endpoints.MapGroup(ApiRoutePrefix).MapParentEndpoints();
            return endpoints;
        }
    }

    extension(IApplicationBuilder app)
    {
        // Sets the security headers and the page culture before the endpoint renders; the culture is async-local, so an
        // endpoint or an endpoint filter could not pass it on to the result execution.
        public IApplicationBuilder UseIdentityPages() =>
            app.UseWhen(
                context => IdentityPages.Routes.Any(route => context.Request.Path.StartsWithSegments(route)),
                pages =>
                {
                    pages.UseMiddleware<SecurityHeadersMiddleware>();
                    pages.UseRequestLocalization(PageLocalization.Options);
                }
            );
    }
}
