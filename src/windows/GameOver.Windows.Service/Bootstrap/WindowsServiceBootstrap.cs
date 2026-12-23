using GameOver.Windows.Application.Bootstrap;
using GameOver.Windows.Application.Server;
using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.Service.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging.EventLog;
using Serilog;
using Serilog.Core;
using Serilog.Extensions.Logging;
using Serilog.Formatting.Compact;

namespace GameOver.Windows.Service.Bootstrap;

internal static class WindowsServiceBootstrap
{
    private const string ServiceName = "GameOver";

    extension(HostApplicationBuilder builder)
    {
        // Configuration sources: docs/architecture/overview.md, section 6.5.
        public HostApplicationBuilder UseServiceConfiguration(ServiceHostPaths paths, string[] filteredArgs)
        {
            var configuration = builder.Configuration;
            configuration.Sources.Clear();
            configuration.AddJsonFile(
                Path.Combine(paths.ContentRoot, "appsettings.json"),
                optional: false,
                reloadOnChange: false
            );
            configuration.AddJsonFile(
                Path.Combine(paths.ContentRoot, $"appsettings.{builder.Environment.EnvironmentName}.json"),
                optional: true,
                reloadOnChange: false
            );
            configuration.AddJsonFile(
                Path.Combine(paths.DataRoot, "appsettings.machine.json"),
                optional: true,
                reloadOnChange: false
            );
            configuration.AddCommandLine(filteredArgs);
            return builder;
        }

        public HostApplicationBuilder AddServiceHost(ServiceHostPaths paths, ServiceRunMode runMode)
        {
            builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(10));
            if (runMode == ServiceRunMode.Service)
                builder.AddServiceLifetime();

            builder.Services.AddMediator(options => options.ServiceLifetime = ServiceLifetime.Scoped);
            var policy = builder.Environment.IsDevelopment()
                ? ServerAddressPolicy.AllowHttp
                : ServerAddressPolicy.HttpsOnly;
            // Before the configuration is bound, so a configured interval wins. There are no notifications in console mode.
            if (runMode == ServiceRunMode.Console)
                builder.AddConsoleRefreshInterval();

            builder
                .Services.AddWindowsApplication(builder.Configuration, policy)
                .AddWindowsInfrastructure(paths.DataRoot);
            builder.Services.AddHostedService<SessionMonitor>();
            builder.Services.AddHostedService<UsageMonitor>();
            builder.Services.AddHostedService<ServerReachabilityCheck>();
            builder.Services.Configure<ConsoleLifetimeOptions>(options => options.SuppressStatusMessages = true);
            builder.Services.AddHostedService(provider => new ServiceLifecycleLogger(
                provider.GetRequiredService<ILogger<ServiceLifecycleLogger>>(),
                runMode
            ));
            return builder;
        }

        // The last registration of IHostLifetime wins. It applies on the same condition as the framework's own.
        private void AddServiceLifetime()
        {
            builder.Services.AddWindowsService(options => options.ServiceName = ServiceName);
            if (WindowsServiceHelpers.IsWindowsService())
                builder.Services.AddSingleton<IHostLifetime, SessionAwareServiceLifetime>();
        }

        private void AddConsoleRefreshInterval() =>
            builder.Services.Configure<SessionOptions>(options => options.RefreshInterval = TimeSpan.FromSeconds(5));

        // ClearProviders is never called: the Event Log provider that AddWindowsService adds must stay.
        // The Warning filter is what the default builder sets and DisableDefaults skips.
        public HostApplicationBuilder AddServiceLogging(ServiceHostPaths paths, ServiceRunMode runMode)
        {
            builder.Logging.AddFilter<EventLogLoggerProvider>(level => level >= LogLevel.Warning);
            builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));
            // Not AddSerilog: it also adds a rule that lets every level through, whatever the configuration says.
            builder.Services.AddSingleton<ILoggerProvider>(_ => new SerilogLoggerProvider(
                CreateFileLogger(paths),
                dispose: true
            ));
            if (runMode == ServiceRunMode.Console)
                builder.Logging.AddConsole();

            return builder;
        }
    }

    // Filtering stays with Microsoft.Extensions.Logging. No enrichers: they would add machine or user names.
    private static Logger CreateFileLogger(ServiceHostPaths paths) =>
        new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.File(
                new CompactJsonFormatter(),
                Path.Combine(paths.DataRoot, "logs", "service-.log"),
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: 14
            )
            .CreateLogger();
}
