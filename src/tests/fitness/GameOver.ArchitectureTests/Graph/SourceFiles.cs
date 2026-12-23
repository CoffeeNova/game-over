namespace GameOver.ArchitectureTests.Graph;

// For the rules that read files instead of assemblies or the project graph.
public static class SourceFiles
{
    public static async Task<IReadOnlyList<(string Path, string Text)>> Read(
        string sourceRoot,
        string folder,
        IReadOnlyList<string> extensions,
        CancellationToken cancellationToken
    )
    {
        var paths = Directory
            .EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(file => extensions.Contains(Path.GetExtension(file)))
            .Select(file => (File: file, RelativePath: Path.GetRelativePath(sourceRoot, file).Replace('\\', '/')))
            .Where(entry => !ProjectGraph.IsBuildOutput(entry.RelativePath));
        List<(string Path, string Text)> files = [];
        foreach (var (file, relativePath) in paths)
            files.Add((relativePath, await File.ReadAllTextAsync(file, cancellationToken)));

        if (files.Count == 0)
            throw new InvalidOperationException($"No {string.Join(", ", extensions)} file was found under {folder}.");

        return files;
    }
}
