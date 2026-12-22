using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.Service.Hosting;

// First statement of Main: ADR-0030, decision 2.
var redirectionGuard = StartupAdapters.CreateRedirectionGuard().Enable();
using var singleInstanceHost = ServiceStartup.CreateHost(
    args,
    ServiceHostPaths.ForMachine(StartupAdapters.CreateKnownFolders()),
    redirectionGuard,
    StartupAdapters.CreateFileSystem()
);
await singleInstanceHost.Host.RunAsync();
