internal static class Repository
{
    // The checkout the script lies in.
    public static string Root => Path.GetFullPath(Path.Combine(ScriptDirectory, "..", "..", ".."));

    private static string ScriptDirectory =>
        AppContext.GetData("EntryPointFileDirectoryPath") as string
        ?? throw new InvalidOperationException("Run the script with dotnet run <file>.cs.");

    public static async Task<string> Git(string[] arguments, CancellationToken cancellationToken)
    {
        var output = await Command.Run("git", ["-C", Root, .. arguments], cancellationToken);
        return output.Trim();
    }

    // The main checkout, which every worktree shares.
    public static async Task<string> FindMainRoot(CancellationToken cancellationToken)
    {
        string[] arguments = ["rev-parse", "--path-format=absolute", "--git-common-dir"];
        var gitFolder = await Git(arguments, cancellationToken);
        return Path.GetFullPath(Path.Combine(gitFolder, ".."));
    }

    // One file for all checkouts, because they share the containers and their data.
    public static string EnvFile(string mainRoot) => Path.Combine(mainRoot, "deploy", "compose", ".env");
}
