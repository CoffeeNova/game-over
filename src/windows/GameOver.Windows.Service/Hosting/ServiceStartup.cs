using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.Service.Bootstrap;

namespace GameOver.Windows.Service.Hosting;

// Order matters (docs/architecture/overview.md, section 6.5): the data root is protected before the host reads
// configuration from it or opens log files in it.
internal static class ServiceStartup
{
    public static IHost CreateHost(
        string[] args,
        ServiceHostPaths paths,
        RedirectionGuardResult redirectionGuard,
        IDataRootProtection protection
    )
    {
        var dataRoot = protection.Protect(paths.DataRoot);
        var instanceLock = SingleInstanceLock.Acquire(paths.DataRoot);
        var builder = ServiceHostFactory.CreateBuilder(args, paths);
        builder.Services.AddSingleton<ISingleInstanceLock>(_ => instanceLock);
        var host = builder.Build();

        // A singleton is disposed with the container only after it was created.
        host.Services.GetRequiredService<ISingleInstanceLock>();
        var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(ServiceStartup));
        StartupReport.Write(logger, new StartupFacts(redirectionGuard, dataRoot, DeveloperMode.IsEnabled()));
        return host;
    }
}
