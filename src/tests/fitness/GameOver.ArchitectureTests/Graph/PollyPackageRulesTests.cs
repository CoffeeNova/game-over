namespace GameOver.ArchitectureTests.Graph;

public sealed class PollyPackageRulesTests
{
    private const string ProjectFile = "tests/unit/Any/Any.csproj";

    [Test]
    public async Task DirectReferenceViolations_ReturnsNone_WhenRealBuildFilesAreScanned()
    {
        // Act
        var violations = await PollyPackageRules.DirectReferenceViolations(
            ProjectGraph.FindSourceRoot(),
            TestContext.CurrentContext.CancellationToken
        );

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase("<PackageReference Include=\"Polly\" />", "Polly")]
    [TestCase("<PackageReference Include=\"Polly.Core\" Version=\"8.7.0\" />", "Polly.Core")]
    [TestCase("<PackageReference Include=\"polly.extensions\" />", "polly.extensions")]
    [TestCase("<PackageReference Include=\"NUnit; Polly.Core\" />", "Polly.Core")]
    [TestCase("<GlobalPackageReference Include=\"Polly.Core\" Version=\"8.7.0\" />", "Polly.Core")]
    [TestCase("<PackageReference Include=\"Microsoft.Extensions.Http.Polly\" />", "Microsoft.Extensions.Http.Polly")]
    [TestCase("<Using Include=\"Polly\" />", "Polly")]
    [TestCase("<Using Include=\"Polly.Retry\" />", "Polly.Retry")]
    public void DirectReferenceViolations_ReportsFile_WhenPollyIsPlanted(string item, string name)
    {
        // Act
        var violations = Check(item);

        // Assert
        var violation = violations.ShouldHaveSingleItem();
        violation.Project.ShouldBe(ProjectFile);
        violation.Detail.ShouldContain($" {name},");
    }

    [TestCase("<PackageReference Include=\"Microsoft.Extensions.Http.Resilience\" />")]
    [TestCase("<PackageReference Include=\"PollyFoo\" />")]
    [TestCase("<PackageVersion Include=\"Polly.Core\" Version=\"8.7.0\" />")]
    [TestCase("<Using Include=\"NUnit.Framework\" />")]
    public void DirectReferenceViolations_ReturnsNone_WhenItemIsAllowed(string item)
    {
        // Act
        var violations = Check(item);

        // Assert
        violations.ShouldBeEmpty();
    }

    private static IReadOnlyList<Violation> Check(string item) =>
        PollyPackageRules.DirectReferenceViolations([
            (ProjectFile, $"<Project><ItemGroup>{item}</ItemGroup></Project>"),
        ]);
}
