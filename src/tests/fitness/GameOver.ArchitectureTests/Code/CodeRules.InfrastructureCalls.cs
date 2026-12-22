using System.Text.RegularExpressions;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

// ADR-0014, Infrastructure calls. Reads the source files, because the net11.0-windows projects cannot be loaded here.
public static partial class CodeRules
{
    private const string TestsPrefix = "tests/";
    private const string InfrastructureProject = ".Infrastructure/";

    // The theme generator has no Infrastructure project, so its one adapter is named here.
    private const string ThemeFilesAdapter = "shared/theming/GameOver.Shared.Theming/Cli/ThemeFiles.cs";

    [GeneratedRegex(
        """
        (?<![\w.])(System\.IO\.)?(File|Directory)\.[A-Z]
        |\bnew\s+(System\.IO\.)?(FileStream|FileInfo|DirectoryInfo|DriveInfo|FileSystemWatcher)\s*\(
        |\bnew\s+(HttpClient|TcpClient|TcpListener|UdpClient|Socket|Process)\s*\(
        |(?<![\w.])Process\.(Start|Get)
        |(?<![\w.])Environment\.(Get(FolderPath|EnvironmentVariable)|SetEnvironmentVariable|Expand|Exit|MachineName|User)
        |(?<![\w.])(Registry|ProtectedData|WindowsIdentity)\.[A-Z]
        |(?<![\w.])DateTime(Offset)?\.(Utc)?Now\b
        |\[(LibraryImport|DllImport)\b
        """,
        RegexOptions.IgnorePatternWhitespace
    )]
    private static partial Regex InfrastructureCall();

    public static IReadOnlyList<Violation> DirectInfrastructureCallViolations(string sourceRoot) =>
        DirectInfrastructureCallViolations(ReadSources(sourceRoot, sourceRoot));

    public static IReadOnlyList<Violation> DirectInfrastructureCallViolations(
        IEnumerable<(string Path, string Text)> files
    ) =>
        [
            .. files
                .Where(file => !MayCallInfrastructure(file.Path))
                .Where(file => CodeLines(file.Text).Any(line => InfrastructureCall().IsMatch(line)))
                .Select(file => new Violation(file.Path, "calls infrastructure directly instead of through a port")),
        ];

    private static bool MayCallInfrastructure(string path) =>
        path.StartsWith(TestsPrefix, StringComparison.Ordinal)
        || path.Contains(InfrastructureProject, StringComparison.Ordinal)
        || string.Equals(path, ThemeFilesAdapter, StringComparison.Ordinal);
}
