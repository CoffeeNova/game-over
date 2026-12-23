// The tokens go to the CLI in a file, never on its command line. The CLI ignores --env next to --env-file,
// so the file is a copy of the environment local with the values added: the last value of a name wins.
internal sealed class BrunoEnvironment : IDisposable
{
    private BrunoEnvironment(string path) => FilePath = path;

    public string FilePath { get; }

    public static async Task<BrunoEnvironment> Create(
        string collection,
        string folder,
        IEnumerable<BrunoVariable> variables,
        CancellationToken cancellationToken
    )
    {
        var local = await File.ReadAllTextAsync(
            Path.Combine(collection, "environments", "local.yml"),
            cancellationToken
        );
        var entries = variables.Select(variable =>
            $"  - name: {Scalar(variable, variable.Name)}\n    value: {Scalar(variable, variable.Value)}\n"
        );
        var text = $"{local.TrimEnd()}\n{string.Concat(entries)}";

        // A random name: calls at the same time do not share the file.
        var environment = new BrunoEnvironment(Path.Combine(folder, $"environment-{Guid.NewGuid():N}.yml"));
        await environment.Write(text, cancellationToken);
        return environment;
    }

    public void Dispose() => File.Delete(FilePath);

    private async Task Write(string text, CancellationToken cancellationToken)
    {
        try
        {
            await File.WriteAllTextAsync(FilePath, text, cancellationToken);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    // In a single-quoted YAML scalar only the quote itself has a meaning, except that a line break is folded.
    private static string Scalar(BrunoVariable variable, string text) =>
        text.AsSpan().ContainsAny('\r', '\n')
            ? throw new ScriptFailure($"The value of {variable.Name} contains a line break.")
            : $"'{text.Replace("'", "''", StringComparison.Ordinal)}'";
}
