namespace GameOver.Shared.Theming.UnitTests;

internal static class RepositoryPaths
{
    public static string Root { get; } = FindRoot();

    public static string ThemesDirectory => Path.Combine(Root, "src", "Shared", "Theming", "themes");

    public static string Combine(string repositoryRelativePath) =>
        Path.Combine(Root, repositoryRelativePath.Replace('/', Path.DirectorySeparatorChar));

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GameOver.slnx")))
            directory = directory.Parent;

        return directory?.FullName
            ?? throw new InvalidOperationException("Repository root with GameOver.slnx was not found.");
    }
}
