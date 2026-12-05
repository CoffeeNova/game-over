using GameOver.Shared.Theming.Cli;
using GameOver.Shared.Theming.Emitters;
using GameOver.Shared.Theming.UnitTests.Themes;

namespace GameOver.Shared.Theming.UnitTests.Cli;

internal sealed class GeneratorCommandTests
{
    private string _root = null!;
    private string _themes = null!;
    private string _output = null!;
    private StringWriter _error = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "gameover-theming-" + Guid.NewGuid().ToString("N"));
        _themes = Path.Combine(_root, "themes");
        _output = Path.Combine(_root, "out");
        Directory.CreateDirectory(_themes);
        _error = new StringWriter();
    }

    [TearDown]
    public void TearDown()
    {
        _error.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("css")]
    [TestCase("axaml")]
    public void Run_WritesOneFilePerTheme_WhenThemesAreValid(string format)
    {
        // Arrange
        WriteTheme("light", new ThemeJsonBuilder().Build());
        WriteTheme("dark", new ThemeJsonBuilder().Build());

        // Act
        var exitCode = Run(format);

        // Assert
        exitCode.ShouldBe(0, _error.ToString());
        Directory
            .GetFiles(_output)
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ShouldBe([$"dark.{format}", $"light.{format}"]);
    }

    [Test]
    public void Run_WritesEmitterOutput_WhenFormatIsCss()
    {
        // Arrange
        File.Copy(Path.Combine(RepositoryPaths.ThemesDirectory, "light.json"), Path.Combine(_themes, "light.json"));

        // Act
        Run("css");

        // Assert
        File.ReadAllText(Path.Combine(_output, "light.css")).ShouldBe(CssEmitter.Emit(RepositoryThemes.Load("light")));
    }

    [Test]
    public void Run_ReturnsOne_WhenThemeIsInvalid()
    {
        // Arrange
        WriteTheme("light", new ThemeJsonBuilder().Build());
        WriteTheme("broken", new ThemeJsonBuilder().Without("color.accent").Build());

        // Act
        var exitCode = Run("css");

        // Assert
        exitCode.ShouldBe(1);
        _error.ToString().ShouldContain($"{Path.Combine(_themes, "broken.json")}: error THEME003: color.accent: ");
        Directory.Exists(_output).ShouldBeFalse();
    }

    [Test]
    public void Run_ReturnsTwo_WhenFormatIsUnknown()
    {
        // Arrange
        WriteTheme("light", new ThemeJsonBuilder().Build());

        // Act
        var exitCode = Run("scss");

        // Assert
        exitCode.ShouldBe(2);
        _error.ToString().ShouldContain("error THEME000:");
    }

    [TestCase]
    [TestCase("--themes")]
    [TestCase("--themes", "a", "--format", "css")]
    [TestCase("--themes", "a", "--format", "css", "--out", "b", "--extra", "c")]
    public void Run_ReturnsTwo_WhenArgumentsAreIncomplete(params string[] args)
    {
        // Act
        var exitCode = GeneratorCommand.Run(args, _error);

        // Assert
        exitCode.ShouldBe(2);
    }

    [Test]
    public void Run_ReturnsTwo_WhenThemesDirectoryIsMissing()
    {
        // Act
        var exitCode = GeneratorCommand.Run(
            ["--themes", Path.Combine(_root, "missing"), "--format", "css", "--out", _output],
            _error
        );

        // Assert
        exitCode.ShouldBe(2);
    }

    [Test]
    public void Run_DeletesStaleOutput_WhenThemeWasRemoved()
    {
        // Arrange
        WriteTheme("light", new ThemeJsonBuilder().Build());
        Directory.CreateDirectory(_output);
        File.WriteAllText(Path.Combine(_output, "removed.css"), "stale");
        File.WriteAllText(Path.Combine(_output, "keep.txt"), "not ours");

        // Act
        Run("css");

        // Assert
        File.Exists(Path.Combine(_output, "removed.css")).ShouldBeFalse();
        File.Exists(Path.Combine(_output, "keep.txt")).ShouldBeTrue();
        File.Exists(Path.Combine(_output, "light.css")).ShouldBeTrue();
    }

    [Test]
    public void Run_IgnoresSchemaFile_WhenPresent()
    {
        // Arrange
        WriteTheme("light", new ThemeJsonBuilder().Build());
        File.WriteAllText(Path.Combine(_themes, "theme.schema.json"), "{}");

        // Act
        var exitCode = Run("css");

        // Assert
        exitCode.ShouldBe(0, _error.ToString());
        File.Exists(Path.Combine(_output, "theme.schema.css")).ShouldBeFalse();
    }

    private int Run(string format) =>
        GeneratorCommand.Run(["--themes", _themes, "--format", format, "--out", _output], _error);

    private void WriteTheme(string id, string json) => File.WriteAllText(Path.Combine(_themes, $"{id}.json"), json);
}
