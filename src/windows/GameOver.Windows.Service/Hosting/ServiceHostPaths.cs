namespace GameOver.Windows.Service.Hosting;

// Not configurable: docs/architecture/overview.md, section 6.5.
internal sealed record ServiceHostPaths(string DataRoot, string ContentRoot)
{
    public static ServiceHostPaths ForMachine() =>
        new(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "GameOver"),
            AppContext.BaseDirectory
        );
}
