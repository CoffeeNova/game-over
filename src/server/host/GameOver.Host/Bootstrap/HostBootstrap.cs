using System.Threading.RateLimiting;
using GameOver.BuildingBlocks.Api.RateLimiting;
using GameOver.BuildingBlocks.Application.Behaviors;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Devices.Api.Bootstrap;
using GameOver.Families.Api.Bootstrap;
using GameOver.Host.Configuration;
using GameOver.Host.ErrorHandling;
using GameOver.Host.Health;
using GameOver.Host.OpenApi;
using GameOver.Host.RateLimiting;
using GameOver.Identity.Api.Bootstrap;
using GameOver.Notifications.Api.Bootstrap;
using GameOver.Policies.Api.Bootstrap;
using GameOver.Realtime.Api.Bootstrap;
using GameOver.Security.Api.Bootstrap;
using GameOver.Usage.Api.Bootstrap;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace GameOver.Host.Bootstrap;

internal static class HostBootstrap
{
    private const string ReadyTag = "ready";
    private const string HostingDiagnosticsCategory = "Microsoft.AspNetCore.Hosting.Diagnostics";
    private const string ForwardedHeadersCategory = "Microsoft.AspNetCore.HttpOverrides.ForwardedHeadersMiddleware";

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

        // Provider-specific rules outrank provider-less ones, so a setting such as
        // Logging__Console__LogLevel__Default=Information would re-enable the category; the rule is therefore repeated
        // for every provider that configuration names. Added last, so it wins ties.
        public WebApplicationBuilder UseLoggingFilters()
        {
            builder.Logging.AddFilter(HostingDiagnosticsCategory, LogLevel.Warning);
            builder.Logging.AddFilter(ForwardedHeadersCategory, LogLevel.Warning);
            builder.Services.PostConfigure<LoggerFilterOptions>(options =>
            {
                var providers = options
                    .Rules.Select(rule => rule.ProviderName)
                    .OfType<string>()
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                foreach (var provider in providers)
                {
                    options.Rules.Add(new(provider, HostingDiagnosticsCategory, LogLevel.Warning, null));
                    options.Rules.Add(new(provider, ForwardedHeadersCategory, LogLevel.Warning, null));
                }
            });
            return builder;
        }
    }

    extension(IServiceCollection services)
    {
        public IServiceCollection AddGameOverHost(IConfiguration configuration)
        {
            services.AddSingleton<IValidateOptions<ProxyOptions>, ProxyOptionsValidator>();
            services
                .AddOptions<ProxyOptions>()
                .Bind(configuration.GetSection(ProxyOptions.SectionName))
                .ValidateOnStart();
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
            services.AddRateLimitRejection();
            services.AddOptions<RateLimiterOptions>().PostConfigure<IServiceProvider>(ComposeGlobalRateLimiter);
            services
                .AddIdentityModule()
                .AddFamiliesModule()
                .AddDevicesModule()
                .AddPoliciesModule()
                .AddUsageModule()
                .AddSecurityModule()
                .AddNotificationsModule()
                .AddRealtimeModule();

            services.AddRazorComponents();
            services.AddLocalization();
            services.AddProblemDetails();
            services.AddExceptionHandler<UnhandledExceptionHandler>();
            services.AddGameOverOpenApi();
            services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: [ReadyTag]);
            return services;
        }
    }

    extension(IServiceProvider services)
    {
        public async Task ValidateStartupOptions(CancellationToken cancellationToken)
        {
            var validator = services.GetService<IAsyncStartupValidator>();
            if (validator is not null)
                await validator.ValidateAsync(cancellationToken);
        }
    }

    extension(WebApplication app)
    {
        public WebApplication UseTrustedProxies()
        {
            var networks = app.Services.GetRequiredService<IOptions<ProxyOptions>>().Value.TrustedNetworks;
            if (networks.Count == 0)
                return app;

            var parsed = networks.Select(System.Net.IPNetwork.Parse).ToList();
            foreach (var network in parsed)
                WarnIfAllAddressesTrusted(app.Logger, network);

            app.UseForwardedHeaders(CreateForwardedHeadersOptions(parsed));
            return app;
        }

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

    private static void ComposeGlobalRateLimiter(RateLimiterOptions options, IServiceProvider services)
    {
        var (network, pairingId) = DevicesModuleBootstrap.GetPairingPollLimiters(services);
        // REVIEW: Is the host-wide, metadata-gated chain the right ownership point for PairingPoll?
        options.GlobalLimiter = options.GlobalLimiter is { } existing
            ? new SharedGlobalRateLimiter(existing, network, pairingId)
            : PartitionedRateLimiter.CreateChained(network, pairingId);
    }

    private static void WarnIfAllAddressesTrusted(ILogger logger, System.Net.IPNetwork network)
    {
        if (network.PrefixLength == 0)
            logger.LogWarning("A trusted proxy network accepts every address in its IP family.");
    }

    private static ForwardedHeadersOptions CreateForwardedHeadersOptions(IReadOnlyList<System.Net.IPNetwork> networks)
    {
        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor,
            ForwardLimit = 1,
        };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var network in networks)
            options.KnownIPNetworks.Add(network);

        return options;
    }
}
