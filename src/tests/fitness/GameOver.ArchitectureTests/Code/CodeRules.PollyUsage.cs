using System.Text.RegularExpressions;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

// ADR-0025, Package and licenses. The rule covers Windows and test projects, whose assemblies this project cannot load,
// so it reads the source files.
public static partial class CodeRules
{
    private static readonly string[] _pollyFolders =
    [
        "server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Http/",
        "windows/GameOver.Windows.Infrastructure/Http/",
        "tests/unit/GameOver.BuildingBlocks.UnitTests/Http/",
        "tests/integration/GameOver.Windows.IntegrationTests/Http/",
        // Planted violations of this rule.
        "tests/fitness/GameOver.ArchitectureTests/",
    ];

    public static async Task<IReadOnlyList<Violation>> PollyUsageViolations(
        string sourceRoot,
        CancellationToken cancellationToken
    ) => PollyUsageViolations(await ReadSources(sourceRoot, sourceRoot, cancellationToken));

    public static IReadOnlyList<Violation> PollyUsageViolations(IEnumerable<(string Path, string Text)> files) =>
        [
            .. files
                .Where(file => !_pollyFolders.Any(folder => file.Path.StartsWith(folder, StringComparison.Ordinal)))
                .Where(file => PollyNamespace().IsMatch(CodeText(file.Text)))
                .Select(file => new Violation(file.Path, "uses Polly outside the HTTP client folders")),
        ];

    [GeneratedRegex(@"\bPolly\b")]
    private static partial Regex PollyNamespace();
}
