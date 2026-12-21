using GameOver.Windows.Service.Hosting;

namespace GameOver.Windows.Service.Bootstrap;

internal static class ServiceHostFactory
{
    private const string ConsoleArgument = "--console";

    public static HostApplicationBuilder CreateBuilder(string[] args, ServiceHostPaths paths)
    {
        var filteredArgs = args.Where(arg => !string.Equals(arg, ConsoleArgument, StringComparison.Ordinal)).ToArray();
        var runMode = RunModeOf(args);

        // The default builder reads DOTNET_ environment variables and user secrets.
        var builder = new HostApplicationBuilder(
            new HostApplicationBuilderSettings
            {
                DisableDefaults = true,
                Args = filteredArgs,
                ContentRootPath = paths.ContentRoot,
            }
        );

        builder.UseServiceConfiguration(paths, filteredArgs);
        builder.AddServiceHost(paths, runMode);
        builder.AddServiceLogging(paths, runMode);
        return builder;
    }

    public static ServiceRunMode RunModeOf(string[] args) =>
        args.Contains(ConsoleArgument, StringComparer.Ordinal) ? ServiceRunMode.Console : ServiceRunMode.Service;
}
