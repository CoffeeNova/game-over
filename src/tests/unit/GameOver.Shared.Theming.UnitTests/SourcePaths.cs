namespace GameOver.Shared.Theming.UnitTests;

internal static class SourcePaths
{
    public static string Root { get; } = FindRoot();

    public static string ThemesDirectory => Path.Combine(Root, "shared", "theming", "themes");

    public static string Combine(string sourceRelativePath) =>
        Path.Combine(Root, sourceRelativePath.Replace('/', Path.DirectorySeparatorChar));

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GameOver.slnx")))
            directory = directory.Parent;

        return directory?.FullName
            ?? throw new InvalidOperationException("Source root with GameOver.slnx was not found.");
    }
}
