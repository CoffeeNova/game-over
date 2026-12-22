using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed class NativeCallRulesTests
{
    private const string Adapter = "windows/GameOver.Windows.Infrastructure/Security/Any.cs";
    private const string PrivateImport =
        "[LibraryImport(\"kernel32.dll\", SetLastError = true)]\n"
        + "[return: MarshalAs(UnmanagedType.Bool)]\n"
        + "private static partial bool Beep(int frequency);";

    [Test]
    public async Task NativeCallViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = await CodeRules.NativeCallViolations(
            ProjectGraph.FindSourceRoot(),
            TestContext.CurrentContext.CancellationToken
        );

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase("internal sealed partial class Sound : ISound")]
    [TestCase("internal sealed partial class Sound(ILogger logger) : SoundBase, ISound")]
    public void NativeCallViolations_ReturnsNone_WhenPrivateImportIsInAdapter(string declaration)
    {
        // Act
        var violations = Check(declaration, PrivateImport);

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase("[LibraryImport(\"kernel32.dll\")]\ninternal static partial bool Beep(int frequency);")]
    [TestCase("[LibraryImport(\"kernel32.dll\")]\nstatic partial bool Beep(int frequency);")]
    [TestCase("[DllImport(\"kernel32.dll\")]\npublic static extern bool Beep(int frequency);")]
    [TestCase("[System.Runtime.InteropServices.DllImport(\"kernel32.dll\")]\ninternal static extern bool Beep();")]
    public void NativeCallViolations_ReportsFile_WhenImportIsNotPrivate(string import)
    {
        // Act
        var violations = Check("internal sealed partial class Sound : ISound", PrivateImport + "\n" + import);

        // Assert
        violations.ShouldHaveSingleItem().Project.ShouldBe(Adapter);
    }

    [TestCase("internal static partial class NativeMethods")]
    [TestCase("internal sealed partial class Sound")]
    [TestCase("internal sealed partial class Sound(ILogger logger)")]
    [TestCase("internal sealed partial class Sound : SoundBase")]
    public void NativeCallViolations_ReportsFile_WhenClassImplementsNoPort(string declaration)
    {
        // Act
        var violations = Check(declaration, PrivateImport);

        // Assert
        violations.ShouldHaveSingleItem().Project.ShouldBe(Adapter);
    }

    [Test]
    public void NativeCallViolations_ReturnsNone_WhenFileIsTest()
    {
        // Act
        var violations = CodeRules.NativeCallViolations([
            ("tests/integration/Any.cs", "static class Native\n{\n" + PrivateImport + "\n}"),
        ]);

        // Assert
        violations.ShouldBeEmpty();
    }

    private static IReadOnlyList<Violation> Check(string declaration, string members) =>
        CodeRules.NativeCallViolations([(Adapter, declaration + "\n{\n" + members + "\n}")]);
}
