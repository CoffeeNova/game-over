namespace GameOver.Server.E2ETests.Stack;

internal static class RepositoryPaths
{
    public static string Root { get; } = FindRoot();
    public static string Workspace => Path.Combine(Root, "src");

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "src", "GameOver.slnx")))
            directory = directory.Parent;
        return directory?.FullName
            ?? throw new InvalidOperationException("The tests do not run from a build output of the repository.");
    }
}
