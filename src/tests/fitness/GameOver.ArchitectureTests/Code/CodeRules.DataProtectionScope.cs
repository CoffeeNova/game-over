using System.Text.RegularExpressions;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

// ADR-0030: the device credential is bound to the LocalSystem account (DPAPI user scope). Machine scope lets any
// user of the PC decrypt it. The Windows projects target net11.0-windows, which this cross-platform test project
// cannot load, so the rule reads the source files.
public static partial class CodeRules
{
    private const string WindowsFolder = "windows";

    [GeneratedRegex(@"DataProtectionScope\s*\.\s*LocalMachine|\(\s*DataProtectionScope\s*\)")]
    private static partial Regex MachineScope();

    public static IReadOnlyList<Violation> LocalMachineScopeViolations(string sourceRoot)
    {
        var files = Directory
            .EnumerateFiles(Path.Combine(sourceRoot, WindowsFolder), "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file))
            .Select(file => (Path.GetRelativePath(sourceRoot, file).Replace('\\', '/'), File.ReadAllText(file)));
        return LocalMachineScopeViolations(files);
    }

    public static IReadOnlyList<Violation> LocalMachineScopeViolations(IEnumerable<(string Path, string Text)> files) =>
        [
            .. files
                .Where(file => UsesMachineScope(file.Text))
                .Select(file => new Violation(
                    file.Path,
                    "uses DataProtectionScope.LocalMachine or casts to DataProtectionScope"
                )),
        ];

    private static bool UsesMachineScope(string text) =>
        text.Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            .Any(line => MachineScope().IsMatch(line));

    private static bool IsBuildOutput(string file) =>
        file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
}
