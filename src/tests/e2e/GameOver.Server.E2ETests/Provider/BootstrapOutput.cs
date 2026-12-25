namespace GameOver.Server.E2ETests.Provider;

internal static class BootstrapOutput
{
    public static IReadOnlyList<string> FindChanges(string output) =>
        [
            .. output
                .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(line => !line.EndsWith(": unchanged", StringComparison.Ordinal)),
        ];
}
