using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed class InfrastructureCallRulesTests
{
    private const string Service = "windows/GameOver.Windows.Service/Any.cs";

    [Test]
    public async Task DirectInfrastructureCallViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = await CodeRules.DirectInfrastructureCallViolations(
            ProjectGraph.FindSourceRoot(),
            TestContext.CurrentContext.CancellationToken
        );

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
    [TestCase("var files = Directory\n    .GetFiles(folder);")]
    [TestCase("var today = DateTime.Today;")]
    [TestCase("var start = Stopwatch.GetTimestamp();")]
    [TestCase("HttpClient client = new();")]
    [TestCase("using FileStream stream = new(path, FileMode.Open);")]
    [TestCase("System.Diagnostics.Process.Start(info);")]
    [TestCase("var folder = System.Environment.GetFolderPath(id);")]
    [TestCase("using static System.IO.File;")]
    [TestCase("using Files = System.IO.File;")]
    [TestCase("using var key = RegistryKey.OpenBaseKey(hive, view);")]
    [TestCase("var host = Dns.GetHostEntry(name);")]
    [TestCase("var folder = Environment.CurrentDirectory;")]
    [TestCase("var folder = Path.GetTempPath();")]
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
    [TestCase(Service, "var name = builder\n    .Environment.EnvironmentName;")]
    [TestCase(Service, "using System.Diagnostics;")]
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
