using GameOver.Web.Host.Configuration;
using GameOver.Web.Host.Csrf;
using GameOver.Web.Host.ErrorHandling;
using GameOver.Web.Host.Forwarding;
using GameOver.Web.Host.PanelFiles;
using GameOver.Web.Host.SignIn;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Forwarder;

namespace GameOver.Web.Host.Bootstrap;

internal static class WebHostBootstrap
{
    private static readonly Dictionary<string, LogLevel> _categoryLimits = new()
    {
        // These log request addresses with their query strings, which can carry authorization codes.
        ["Microsoft.AspNetCore.Hosting.Diagnostics"] = LogLevel.Warning,
        ["Yarp.ReverseProxy.Forwarder.HttpForwarder"] = LogLevel.Warning,

        // Its error records can hold tokens and account data. SignInEvents logs every failure without them.
        ["Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectHandler"] = LogLevel.None,
    };

    extension(WebApplicationBuilder builder)
    {
        // User secrets are added first, so environment variables win (ADR-0019).
        public WebApplicationBuilder UseConfigurationSources()
        {
            builder.Configuration.Sources.Clear();
            if (builder.Environment.IsDevelopment())
                builder.Configuration.AddUserSecrets(typeof(WebHostBootstrap).Assembly, optional: true);

            builder.Configuration.AddEnvironmentVariables("ASPNETCORE_");
            builder.Configuration.AddEnvironmentVariables("DOTNET_");
            builder.Configuration.AddEnvironmentVariables();
            return builder;
        }

        // A rule for one log provider outranks a general one, so Logging__Console__LogLevel__Default would lift the
        // limits. They are therefore repeated for every configured provider, last, so they win ties.
        public WebApplicationBuilder UseLoggingFilters()
        {
            foreach (var (category, level) in _categoryLimits)
                builder.Logging.AddFilter(category, level);

            builder.Services.PostConfigure<LoggerFilterOptions>(LimitEveryProvider);
            return builder;
        }
    }

    extension(IServiceCollection services)
    {
        public IServiceCollection AddPanelHost(IConfiguration configuration)
        {
            services.AddValidatedOptions<OidcOptions, OidcOptionsValidator>(
                configuration.GetSection(OidcOptions.SectionName)
            );
            services.AddValidatedOptions<PanelOptions, PanelOptionsValidator>(
                configuration.GetSection(PanelOptions.SectionName)
            );
            services.AddValidatedOptions<ApiOptions, ApiOptionsValidator>(
                configuration.GetSection(ApiOptions.SectionName)
            );
            services.AddSignIn();
            services.AddHttpForwarder();
            services.AddSingleton<HttpTransformer, ApiRequestTransformer>();
            services.AddSingleton<IApiForwarder, ApiForwarder>();
            services.AddProblemDetails();
            services.AddExceptionHandler<UnhandledExceptionHandler>();
            return services;
        }

        private void AddValidatedOptions<TOptions, TValidator>(IConfigurationSection section)
            where TOptions : class
            where TValidator : class, IValidateOptions<TOptions>
        {
            services.AddSingleton<IValidateOptions<TOptions>, TValidator>();
            services.AddOptions<TOptions>().Bind(section).ValidateOnStart();
        }
    }

    extension(WebApplication app)
    {
        public WebApplication UsePanelHost()
        {
            app.UseExceptionHandler();
            app.UseMiddleware<PanelOriginMiddleware>();
            // After the panel's origin is set: it decides whether the request counts as HTTPS.
            app.UseHsts();
            app.Use(AddSecurityHeaders);
            app.Use(PreventAuthCaching);
            app.UseRouting();
            app.UseMiddleware<CsrfMiddleware>();
            app.UseAuthentication();
            app.UseAuthorization();
            return app;
        }

        public WebApplication MapPanelHostEndpoints()
        {
            app.MapAuthEndpoints();
            app.MapForwarding();
            app.MapPanelFiles();
            return app;
        }
    }

    // Set when the answer starts, because the exception handler clears the headers of a failed request.
    private static Task AddSecurityHeaders(HttpContext context, RequestDelegate next)
    {
        // UseHsts has set it already, or left it out.
        var transportSecurity = context.Response.Headers.StrictTransportSecurity;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.StrictTransportSecurity = transportSecurity;
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers.ContentSecurityPolicy = "frame-ancestors 'none'";
            return Task.CompletedTask;
        });
        return next(context);
    }

    private static Task PreventAuthCaching(HttpContext context, RequestDelegate next)
    {
        if (context.Request.Path.StartsWithSegments(AuthEndpoints.PathPrefix))
            context.Response.Headers.CacheControl = "no-store";

        return next(context);
    }

    private static void LimitEveryProvider(LoggerFilterOptions options)
    {
        var providers = options
            .Rules.Select(rule => rule.ProviderName)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        foreach (var provider in providers)
        {
            foreach (var (category, level) in _categoryLimits)
                options.Rules.Add(new(provider, category, level, null));
        }
    }
}
