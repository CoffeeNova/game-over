using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.Service.Hosting;

// First: the process must not follow junctions made by non-administrators from here on.
var redirectionGuard = RedirectionGuard.Enable();
using var host = ServiceStartup.CreateHost(
    args,
    ServiceHostPaths.ForMachine(),
    redirectionGuard,
    DataRootProtections.Create()
);
await host.RunAsync();
