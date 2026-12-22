using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GameOver.ArchitectureTests.Graph;

// ADR-0025, Package and licenses. The project graph leaves out test projects and shared build files, so the rule reads
// the files itself. PackageVersion is allowed: it can raise a transitive version without a direct reference.
public static partial class PollyPackageRules
{
    [GeneratedRegex(@"^Polly(\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex PollyName();

    public static IReadOnlyList<Violation> DirectReferenceViolations(string sourceRoot) =>
        DirectReferenceViolations(ReadBuildFiles(sourceRoot));

    public static IReadOnlyList<Violation> DirectReferenceViolations(IEnumerable<(string Path, string Text)> files) =>
        [
            .. files.SelectMany(file =>
                PollyItems(XDocument.Parse(file.Text))
                    .Select(item => new Violation(
                        file.Path,
                        $"has {item.Element} {item.Name}, but Polly is allowed only as a transitive dependency"
                    ))
            ),
        ];

    private static IEnumerable<(string Element, string Name)> PollyItems(XDocument document) =>
        document
            .Descendants()
            .Where(element => element.Name.LocalName is "PackageReference" or "GlobalPackageReference" or "Using")
            .SelectMany(element => Names(element).Select(name => (element.Name.LocalName, name)))
            .Where(item => PollyName().IsMatch(item.name));

    private static string[] Names(XElement element) =>
        (element.Attribute("Include")?.Value ?? string.Empty).Split(
            ';',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );

    private static List<(string Path, string Text)> ReadBuildFiles(string sourceRoot)
    {
        var files = Directory
            .EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".csproj" or ".props" or ".targets")
            .Select(file => (File: file, RelativePath: Path.GetRelativePath(sourceRoot, file).Replace('\\', '/')))
            .Where(entry => !ProjectGraph.IsBuildOutput(entry.RelativePath))
            .Select(entry => (entry.RelativePath, File.ReadAllText(entry.File)))
            .ToList();
        if (files.Count == 0)
            throw new InvalidOperationException($"No build file was found under {sourceRoot}.");

        return files;
    }
}
