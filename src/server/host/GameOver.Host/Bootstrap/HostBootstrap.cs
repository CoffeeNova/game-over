using GameOver.BuildingBlocks.Application.Behaviors;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Devices.Api.Bootstrap;
using GameOver.Families.Api.Bootstrap;
using GameOver.Host.Configuration;
using GameOver.Host.ErrorHandling;
using GameOver.Host.Health;
using GameOver.Host.OpenApi;
using GameOver.Identity.Api.Bootstrap;
using GameOver.Notifications.Api.Bootstrap;
using GameOver.Policies.Api.Bootstrap;
using GameOver.Realtime.Api.Bootstrap;
using GameOver.Security.Api.Bootstrap;
using GameOver.Usage.Api.Bootstrap;
using Microsoft.Extensions.Options;
using Npgsql;

namespace GameOver.Host.Bootstrap;

internal static class HostBootstrap
{
    private const string ReadyTag = "ready";
    private const string HostingDiagnosticsCategory = "Microsoft.AspNetCore.Hosting.Diagnostics";

    extension(WebApplicationBuilder builder)
    {
        // Deployed environments read only environment variables (backend.md); no files, no command line. In
        // Development, user secrets hold local secrets (ADR-0019); added first so environment variables win.
        public WebApplicationBuilder UseConfigurationSources()
        {
            builder.Configuration.Sources.Clear();
            if (builder.Environment.IsDevelopment())
                builder.Configuration.AddUserSecrets(typeof(HostBootstrap).Assembly, optional: true);

            builder.Configuration.AddEnvironmentVariables("ASPNETCORE_");
            builder.Configuration.AddEnvironmentVariables("DOTNET_");
            builder.Configuration.AddEnvironmentVariables();
            return builder;
        }

        // The "Request starting" line of this category prints the full URL with its query string, which for the email
        // confirm page is the verification token (GET /verify-email?token=...). Set in code, in every environment;
        // warnings and errors of the category still pass. Provider-specific rules outrank provider-less ones, so a
        // setting such as Logging__Console__LogLevel__Default=Information would bring the line back; the rule is
        // therefore repeated for every provider that configuration names. Added last, so it wins ties.
        public WebApplicationBuilder UseLoggingFilters()
        {
            builder.Logging.AddFilter(HostingDiagnosticsCategory, LogLevel.Warning);
            builder.Services.PostConfigure<LoggerFilterOptions>(options =>
            {
                var providers = options
                    .Rules.Select(rule => rule.ProviderName)
                    .OfType<string>()
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                foreach (var provider in providers)
                    options.Rules.Add(new(provider, HostingDiagnosticsCategory, LogLevel.Warning, null));
            });
            return builder;
        }
    }

    extension(IServiceCollection services)
    {
        public IServiceCollection AddGameOverHost(IConfiguration configuration)
        {
            services
                .AddOptions<DatabaseOptions>()
                .Bind(configuration.GetSection(DatabaseOptions.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();
            services.AddSingleton(serviceProvider =>
                NpgsqlDataSource.Create(
                    serviceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString
                )
            );

            services.AddMediator(options =>
            {
                options.ServiceLifetime = ServiceLifetime.Scoped;
                options.PipelineBehaviors = [typeof(LoggingBehavior<,>), typeof(TransactionBehavior<,>)];
            });

            services.AddBuildingBlocksInfrastructure();
            services
                .AddIdentityModule()
                .AddFamiliesModule()
                .AddDevicesModule()
                .AddPoliciesModule()
                .AddUsageModule()
                .AddSecurityModule()
                .AddNotificationsModule()
                .AddRealtimeModule();

            // Server-rendered pages: static rendering only, no interactivity (ADR-0023).
            services.AddRazorComponents();
            services.AddLocalization();
            services.AddProblemDetails();
            services.AddExceptionHandler<UnhandledExceptionHandler>();
            services.AddGameOverOpenApi();
            services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: [ReadyTag]);
            return services;
        }
    }

    extension(WebApplication app)
    {
        public WebApplication MapGameOverEndpoints()
        {
            app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
            app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains(ReadyTag) });
            app.MapIdentityEndpoints();
            app.MapFamiliesEndpoints();
            app.MapDevicesEndpoints();
            app.MapPoliciesEndpoints();
            app.MapUsageEndpoints();
            app.MapSecurityEndpoints();
            app.MapNotificationsEndpoints();
            app.MapRealtimeEndpoints();
            return app;
        }
    }
}
