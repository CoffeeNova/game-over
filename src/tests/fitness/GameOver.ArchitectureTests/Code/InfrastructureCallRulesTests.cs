using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed class InfrastructureCallRulesTests
{
    private const string Service = "windows/GameOver.Windows.Service/Any.cs";

    [Test]
    public void DirectInfrastructureCallViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = CodeRules.DirectInfrastructureCallViolations(ProjectGraph.FindSourceRoot());

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase("var text = File.ReadAllText(path);")]
    [TestCase("var texts = names.Select(File.ReadAllText);")]
    [TestCase("System.IO.Directory.CreateDirectory(path);")]
    [TestCase("using var stream = new FileStream(path, FileMode.Open);")]
    [TestCase("var security = new DirectoryInfo(path).GetAccessControl();")]
    [TestCase("using var client = new HttpClient();")]
    [TestCase("using var process = Process.Start(info);")]
    [TestCase("var folder = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);")]
    [TestCase("var blob = ProtectedData.Protect(secret, null, scope);")]
    [TestCase("using var identity = WindowsIdentity.GetCurrent();")]
    [TestCase("var now = DateTimeOffset.UtcNow;")]
    [TestCase("[LibraryImport(\"kernel32.dll\")]")]
    public void DirectInfrastructureCallViolations_ReportsFile_WhenCallIsOutsideInfrastructure(string line)
    {
        // Act
        var violations = CodeRules.DirectInfrastructureCallViolations([(Service, line)]);

        // Assert
        violations.ShouldHaveSingleItem().Project.ShouldBe(Service);
    }

    [TestCase(Service, "// File.ReadAllText would follow the link.")]
    [TestCase(Service, "var name = Path.Combine(folder, builder.Environment.EnvironmentName);")]
    [TestCase(Service, "return TypedResults.File(bytes);")]
    [TestCase(Service, "var file = _files.OpenExclusively(path);")]
    [TestCase("windows/GameOver.Windows.Infrastructure/Storage/Any.cs", "File.Delete(path);")]
    [TestCase("tests/unit/Any.cs", "File.Delete(path);")]
    [TestCase("shared/theming/GameOver.Shared.Theming/Cli/ThemeFiles.cs", "File.Delete(path);")]
    public void DirectInfrastructureCallViolations_ReturnsNone_WhenLineIsAllowed(string path, string line)
    {
        // Act
        var violations = CodeRules.DirectInfrastructureCallViolations([(path, line)]);

        // Assert
        violations.ShouldBeEmpty();
    }
}
