namespace GameOver.Windows.Service.Hosting;

// Neither root comes from configuration, so no settings file can redirect logs or data into an unprotected folder.
internal sealed record ServiceHostPaths(string DataRoot, string ContentRoot)
{
    public static ServiceHostPaths ForMachine() =>
        new(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "GameOver"),
            AppContext.BaseDirectory
        );
}
