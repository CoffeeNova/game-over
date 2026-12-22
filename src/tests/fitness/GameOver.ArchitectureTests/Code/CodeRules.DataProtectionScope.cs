using System.Text.RegularExpressions;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

// ADR-0030, decision 6. The Windows projects target net11.0-windows, which this cross-platform test project cannot
// load, so the rule reads the source files.
public static partial class CodeRules
{
    private const string WindowsFolder = "windows";
    private const string DataProtectionScopeType = @"System\.Security\.Cryptography\.DataProtectionScope";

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

    public static IReadOnlyList<Violation> LocalMachineScopeViolations(string sourceRoot)
    {
        var windowsRoot = Path.Combine(sourceRoot, WindowsFolder);
        var files = Directory
            .EnumerateFiles(windowsRoot, "*.cs", SearchOption.AllDirectories)
            .Select(file => (File: file, RelativePath: Path.GetRelativePath(sourceRoot, file).Replace('\\', '/')))
            .Where(entry => !ProjectGraph.IsBuildOutput(entry.RelativePath))
            .Select(entry => (entry.RelativePath, File.ReadAllText(entry.File)))
            .ToList();
        if (files.Count == 0)
            throw new InvalidOperationException($"No .cs file was found under {windowsRoot}.");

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

    private static bool UsesMachineScope(string text) =>
        text.Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            .Any(line => MachineScope().IsMatch(line));
}
