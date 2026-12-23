using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.Service.Bootstrap;
using GameOver.Windows.Service.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;

// First statement of Main: ADR-0030, decision 2.
var redirectionGuard = StartupAdapters.CreateRedirectionGuard().Enable();
if (ServiceHostFactory.RunModeOf(args) == ServiceRunMode.Service && WindowsServiceHelpers.IsWindowsService())
{
    using var loggerFactory = WindowsServiceBootstrap.CreateStartupLoggerFactory();
    using var connection = new ServiceConnection(
        WindowsServiceBootstrap.ServiceName,
        WindowsServiceBootstrap.ConnectionStopTimeout
    );
    var logger = loggerFactory.CreateLogger(nameof(ServiceRunner));
    return await ServiceRunner.Run(connection, () => CreateHost(connection), logger);
}

using var singleInstanceHost = CreateHost();
await singleInstanceHost.Host.RunAsync();
return 0;

SingleInstanceHost CreateHost(IServiceConnection? connection = null) =>
    ServiceStartup.CreateHost(
        args,
        ServiceHostPaths.ForMachine(StartupAdapters.CreateKnownFolders()),
        redirectionGuard,
        StartupAdapters.CreateFileSystem(),
        connection
    );
