using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.Service.Hosting;

// First statement of Main: ADR-0030, decision 2.
var redirectionGuard = RedirectionGuard.Enable();
using var startedHost = ServiceStartup.CreateHost(
    args,
    ServiceHostPaths.ForMachine(),
    redirectionGuard,
    DataRootProtections.Create()
);
await startedHost.Host.RunAsync();
