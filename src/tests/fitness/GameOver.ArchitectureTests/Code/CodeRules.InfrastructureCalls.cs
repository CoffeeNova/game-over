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
        (?<![\w.])(System\.IO\.)?(File|Directory)\s*\.\s*[A-Z]
        |(?<![\w.])(System\.IO\.)?Path\s*\.\s*GetTemp
        |(?<![\w.])(System\.Diagnostics\.)?(Process\s*\.\s*(Start|Get)|Stopwatch\s*\.\s*[A-Z])
        |(?<![\w.])(System\.)?Environment\s*\.\s*(Get(FolderPath|EnvironmentVariable)|SetEnvironmentVariable|Expand|Exit)
        |(?<![\w.])(System\.)?Environment\s*\.\s*(CurrentDirectory|MachineName|User)
        |(?<![\w.])(System\.)?DateTime(Offset)?\s*\.\s*(UtcNow|Now|Today)\b
        |(?<![\w.])(Registry|RegistryKey|Dns|ProtectedData|WindowsIdentity)\s*\.\s*[A-Z]
        |\bnew\s+([\w.]+\.)?(FileStream|FileInfo|DirectoryInfo|DriveInfo|FileSystemWatcher)\s*\(
        |\bnew\s+([\w.]+\.)?(HttpClient|TcpClient|TcpListener|UdpClient|Socket|Process|Stopwatch)\s*\(
        |\b(FileStream|FileInfo|DirectoryInfo|DriveInfo|FileSystemWatcher)\??\s+\w+\s*=\s*new\s*\(
        |\b(HttpClient|TcpClient|TcpListener|UdpClient|Socket|Process|Stopwatch)\??\s+\w+\s*=\s*new\s*\(
        |\busing\s+(static\s+|\w+\s*=\s*)System\.(IO\.(File|Directory)|Environment|Diagnostics\.(Process|Stopwatch))\s*;
        |\[(LibraryImport|DllImport)\b
        """,
        RegexOptions.IgnorePatternWhitespace
    )]
    private static partial Regex InfrastructureCall();

    public static async Task<IReadOnlyList<Violation>> DirectInfrastructureCallViolations(
        string sourceRoot,
        CancellationToken cancellationToken
    ) => DirectInfrastructureCallViolations(await ReadSources(sourceRoot, sourceRoot, cancellationToken));

    public static IReadOnlyList<Violation> DirectInfrastructureCallViolations(
        IEnumerable<(string Path, string Text)> files
    ) =>
        [
            .. files
                .Where(file => !MayCallInfrastructure(file.Path))
                .Where(file => InfrastructureCall().IsMatch(CodeText(file.Text)))
                .Select(file => new Violation(file.Path, "calls infrastructure directly instead of through a port")),
        ];

    // One text, not single lines: the formatter may wrap a call after the type name.
    private static string CodeText(string text) => string.Join('\n', CodeLines(text));

    private static bool MayCallInfrastructure(string path) =>
        path.StartsWith(TestsPrefix, StringComparison.Ordinal)
        || path.Contains(InfrastructureProject, StringComparison.Ordinal)
        || string.Equals(path, ThemeFilesAdapter, StringComparison.Ordinal);
}
