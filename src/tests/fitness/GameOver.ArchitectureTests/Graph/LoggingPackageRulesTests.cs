using System.Xml.Linq;

namespace GameOver.ArchitectureTests.Graph;

// The package contains a run-time DLL, and dotnet publish leaves out packages with PrivateAssets="all"
// (csharp-style.md, Logging). Tests run from the build output, which has the DLL, so they do not notice.
public sealed class LoggingPackageRulesTests
{
    private const string LoggingPackage = "stbychkov.AutoLoggerMessage";

    [Test]
    public void LoggingPackage_KeepsRuntimeAssetsPublic_InEveryProject()
    {
        // Arrange
        var root = ProjectGraph.FindSourceRoot();

        // Act
        var references = ProjectGraph
            .Load(root)
            .Projects.Values.Where(project => project.PackageReferences.Contains(LoggingPackage))
            .Select(project => (project.Name, PrivateAssets: ReadPrivateAssets(root, project)))
            .ToList();

        // Assert
        references.ShouldNotBeEmpty();
        references.Where(reference => HidesRuntime(reference.PrivateAssets)).ShouldBeEmpty();
    }

    private static string ReadPrivateAssets(string root, ProjectInfo project) =>
        XDocument
            .Load(Path.Combine(root, project.Directory, $"{project.Name}.csproj"))
            .Descendants("PackageReference")
            .Single(element => element.Attribute("Include")?.Value == LoggingPackage)
            .Attribute("PrivateAssets")
            ?.Value
        ?? string.Empty;

    private static bool HidesRuntime(string privateAssets) =>
        privateAssets
            .Split(';', StringSplitOptions.TrimEntries)
            .Any(asset => asset.ToUpperInvariant() is "ALL" or "RUNTIME");
}
