using System.Text.RegularExpressions;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

// ADR-0030, decision 6. The Windows projects target net11.0-windows, which this cross-platform test project cannot
// load, so the rule reads the source files.
public static partial class CodeRules
{
    private const string WindowsFolder = "windows";
    private const string DataProtectionScopeType = @"System\.Security\.Cryptography\.DataProtectionScope";

    public static async Task<IReadOnlyList<Violation>> LocalMachineScopeViolations(
        string sourceRoot,
        CancellationToken cancellationToken
    )
    {
        var windowsRoot = Path.Combine(sourceRoot, WindowsFolder);
        var files = await ReadSources(sourceRoot, windowsRoot, cancellationToken);
        return LocalMachineScopeViolations(files);
    }

    public static IReadOnlyList<Violation> LocalMachineScopeViolations(IEnumerable<(string Path, string Text)> files) =>
        [
            .. files
                .Where(file => UsesMachineScope(file.Text))
                .Select(file => new Violation(
                    file.Path,
                    "uses DataProtectionScope.LocalMachine, casts to DataProtectionScope, "
                        + "or imports it with using static or an alias"
                )),
        ];

    [GeneratedRegex(
        @"DataProtectionScope\s*\.\s*LocalMachine"
            + @"|\(\s*DataProtectionScope\s*\)"
            + @"|using\s+static\s+"
            + DataProtectionScopeType
            + @"\s*;"
            + @"|using\s+\w+\s*=\s*"
            + DataProtectionScopeType
            + @"\s*;"
    )]
    private static partial Regex MachineScope();

    private static bool UsesMachineScope(string text) => CodeLines(text).Any(line => MachineScope().IsMatch(line));

    private static Task<IReadOnlyList<(string Path, string Text)>> ReadSources(
        string sourceRoot,
        string folder,
        CancellationToken cancellationToken
    ) => SourceFiles.Read(sourceRoot, folder, [".cs", ".razor"], cancellationToken);

    private static IEnumerable<string> CodeLines(string text) =>
        text.Split('\n').Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal));
}
