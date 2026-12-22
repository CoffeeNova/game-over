using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GameOver.ArchitectureTests.Graph;

// ADR-0025, Package and licenses. The project graph leaves out test projects and shared build files, so the rule reads
// the files itself.
public static partial class PollyPackageRules
{
    public static async Task<IReadOnlyList<Violation>> DirectReferenceViolations(
        string sourceRoot,
        CancellationToken cancellationToken
    )
    {
        var files = await SourceFiles.Read(
            sourceRoot,
            sourceRoot,
            [".csproj", ".props", ".targets"],
            cancellationToken
        );
        return DirectReferenceViolations(files);
    }

    public static IReadOnlyList<Violation> DirectReferenceViolations(IEnumerable<(string Path, string Text)> files) =>
        [
            .. files.SelectMany(file =>
                PollyItems(XDocument.Parse(file.Text))
                    .Select(item => new Violation(
                        file.Path,
                        $"has {item.Element} {item.Name}, but Polly is allowed only as a transitive dependency of Microsoft.Extensions.Http.Resilience"
                    ))
            ),
        ];

    private static IEnumerable<(string Element, string Name)> PollyItems(XDocument document) =>
        document
            .Descendants()
            .Where(element => element.Name.LocalName is "PackageReference" or "GlobalPackageReference" or "Using")
            .SelectMany(element => ProjectGraph.IncludedNames(element).Select(name => (element.Name.LocalName, name)))
            .Where(item => PollyName().IsMatch(item.name));

    [GeneratedRegex(@"^(Microsoft\.Extensions\.Http\.)?Polly(\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex PollyName();
}
