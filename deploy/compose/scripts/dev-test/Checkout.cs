// Root is the checkout the script lies in; MainRoot is the main checkout, which every worktree shares.
internal sealed record Checkout(string Root, string MainRoot, string Commit)
{
    public string EnvFile => Repository.EnvFile(MainRoot);

    public string ComposeFile => Path.Combine(Root, "deploy", "compose", "docker-compose.dev.yml");

    public string Workspace => Path.Combine(Root, "src");

    public static async Task<Checkout> Find(CancellationToken cancellationToken)
    {
        var mainRoot = await Repository.FindMainRoot(cancellationToken);
        var commit = await Repository.Git(["rev-parse", "HEAD"], cancellationToken);
        return new Checkout(Repository.Root, mainRoot, commit);
    }

    public static async Task<bool> HasUncommittedChanges(CancellationToken cancellationToken)
    {
        var changes = await Repository.Git(["status", "--porcelain"], cancellationToken);
        return changes.Length > 0;
    }

    public bool IsRoot(string path) =>
        string.Equals(
            Root,
            path,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal
        );
}
