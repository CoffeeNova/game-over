// Root is the checkout the script lies in; MainRoot is the main checkout, which every worktree shares.
internal sealed record Checkout(string Root, string MainRoot, string Commit)
{
    public string EnvFile => Path.Combine(MainRoot, "deploy", "compose", ".env");

    public string ComposeFile => Path.Combine(Root, "deploy", "compose", "docker-compose.dev.yml");

    public string Workspace => Path.Combine(Root, "src");

    private static string ScriptDirectory =>
        AppContext.GetData("EntryPointFileDirectoryPath") as string
        ?? throw new InvalidOperationException("Run the script with dotnet run <file>.cs.");

    public static async Task<Checkout> Find(CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(Path.Combine(ScriptDirectory, "..", "..", ".."));
        var gitFolder = await Git(root, ["rev-parse", "--path-format=absolute", "--git-common-dir"], cancellationToken);
        var mainRoot = Path.GetFullPath(Path.Combine(gitFolder, ".."));
        return new Checkout(root, mainRoot, await Git(root, ["rev-parse", "HEAD"], cancellationToken));
    }

    public async Task<bool> HasUncommittedChanges(CancellationToken cancellationToken)
    {
        var changes = await Git(Root, ["status", "--porcelain"], cancellationToken);
        return changes.Length > 0;
    }

    public bool IsRoot(string path) =>
        string.Equals(
            Root,
            path,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal
        );

    private static async Task<string> Git(string root, string[] arguments, CancellationToken cancellationToken)
    {
        var output = await Command.Run("git", ["-C", root, .. arguments], cancellationToken);
        return output.Trim();
    }
}
