using GameOver.Web.Host.Configuration;
using GameOver.Web.Host.Csrf;
using GameOver.Web.Host.ErrorHandling;
using GameOver.Web.Host.PanelFiles;
using GameOver.Web.Host.SignIn;
using Microsoft.Extensions.Options;

namespace GameOver.Web.Host.Bootstrap;

internal static class WebHostBootstrap
{
    // These log request addresses with their query strings, which can carry authorization codes and WebSocket tokens.
    private static readonly string[] _addressLoggingCategories =
    [
        "Microsoft.AspNetCore.Hosting.Diagnostics",
        "Yarp.ReverseProxy.Forwarder.HttpForwarder",
    ];

    extension(WebApplicationBuilder builder)
    {
        // Deployed environments read only environment variables; no files, no command line. In Development, user
        // secrets hold local secrets (ADR-0019); added first so environment variables win.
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

        // Provider-specific rules outrank provider-less ones, so a setting such as
        // Logging__Console__LogLevel__Default=Information would re-enable the categories; the rules are therefore
        // repeated for every provider that configuration names. Added last, so they win ties.
        public WebApplicationBuilder UseLoggingFilters()
        {
            foreach (var category in _addressLoggingCategories)
                builder.Logging.AddFilter(category, LogLevel.Warning);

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
            app.Use(PreventAuthCaching);
            app.UseRouting();
            app.UseMiddleware<CsrfMiddleware>();
            return app;
        }

        public WebApplication MapPanelHostEndpoints()
        {
            app.MapAuthEndpoints();
            app.MapPanelFiles();
            return app;
        }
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
            foreach (var category in _addressLoggingCategories)
                options.Rules.Add(new(provider, category, LogLevel.Warning, null));
        }
    }
}
