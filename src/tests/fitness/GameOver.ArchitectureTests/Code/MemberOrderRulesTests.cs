using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed class MemberOrderRulesTests
{
    private const string AnyFile = "server/Any.cs";
    private const string Field = "private static readonly int _field = 1;";
    private const string Constant = "public const int Constant = 1;";
    private const string Constructor = "public Sample() { }";
    private const string PublicMethod = "public void Visible() { }";
    private const string PrivateMethod = "private void Hidden() { }";
    private const string NativeImport = "[LibraryImport(\"kernel32.dll\")]\nprivate static partial void Native();";
    private const string NestedType = "private enum Nested { One }";

    [Test]
    public async Task MemberOrderViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = await CodeRules.MemberOrderViolations(
            ProjectGraph.FindSourceRoot(),
            TestContext.CurrentContext.CancellationToken
        );

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void MemberOrderViolations_ReturnsNone_WhenOrderIsRight()
    {
        // Act
        var violations = Check(
            Constant,
            Field,
            Constructor,
            PublicMethod,
            PrivateMethod,
            NativeImport,
            NestedType,
            "public union Result(int, string);",
            "public delegate void Changed();"
        );

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase(Field, Constant, "Constant: a constant must stand before fields")]
    [TestCase(Constructor, Field, "_field: a field must stand before constructors")]
    [TestCase(Constructor, "public event Action Changed;", "Changed: a field must stand before constructors")]
    [TestCase(Constructor, Constant, "Constant: a constant must stand before constructors")]
    [TestCase(PublicMethod, Constructor, "Sample: a constructor must stand before non-private members")]
    [TestCase(PublicMethod, "static Sample() { }", "Sample: a constructor must stand before non-private members")]
    [TestCase(PrivateMethod, PublicMethod, "Visible: a non-private member must stand before private members")]
    [TestCase(NativeImport, PrivateMethod, "Hidden: a private member must stand before P/Invoke declarations")]
    [TestCase(NestedType, NativeImport, "Native: a P/Invoke declaration must stand before nested types")]
    [TestCase(NestedType, PrivateMethod, "Hidden: a private member must stand before nested types")]
    public void MemberOrderViolations_ReportsMember_WhenGroupIsMisplaced(string above, string member, string detail)
    {
        // Arrange
        var line = 4 + above.Count(character => character == '\n');

        // Act
        var violations = Check(above, member);

        // Assert
        violations.ShouldHaveSingleItem().ShouldBe(new Violation($"{AnyFile}:{line}", "Sample." + detail));
    }

    [TestCase("internal void Member() { }")]
    [TestCase("protected void Member() { }")]
    [TestCase("private protected void Member() { }")]
    [TestCase("void IDisposable.Dispose() { }")]
    [TestCase("~Sample() { }")]
    [TestCase("extension(string text) { public int Size => text.Length; }")]
    public void MemberOrderViolations_CountsMemberAsNonPrivate_WhenItIsNotPrivate(string member)
    {
        // Act
        var violations = Check(PrivateMethod, member);

        // Assert
        violations
            .ShouldHaveSingleItem()
            .Detail.ShouldEndWith("a non-private member must stand before private members");
    }

    [TestCase("class", 1)]
    [TestCase("interface", 0)]
    public void MemberOrderViolations_UsesDefaultAccess_WhenModifierIsMissing(string kind, int expected)
    {
        // Arrange
        var source = $"{kind} Sample\n{{\nvoid Implicit() {{ }}\n{PublicMethod}\n}}";

        // Act
        var violations = CodeRules.MemberOrderViolations([(AnyFile, source)]);

        // Assert
        violations.Count.ShouldBe(expected);
    }

    [TestCase("private sealed class Inner", "Inner")]
    [TestCase("private record struct Inner", "Inner")]
    [TestCase("extension(string text)", "extension")]
    public void MemberOrderViolations_ReportsMember_WhenItsTypeIsInsideAnotherType(string header, string name)
    {
        // Act
        var violations = Check(header + "\n{\n" + PrivateMethod + "\n" + PublicMethod + "\n}");

        // Assert
        violations
            .ShouldHaveSingleItem()
            .Detail.ShouldBe($"{name}.Visible: a non-private member must stand before private members");
    }

    [Test]
    public void MemberOrderViolations_ReportsOne_WhenHelperStandsAboveSeveralPublicMembers()
    {
        // Act
        var violations = Check(PrivateMethod, PublicMethod, "public void Second() { }", "public void Third() { }");

        // Assert
        violations.ShouldHaveSingleItem().Detail.ShouldStartWith("Sample.Visible:");
    }

    [TestCase("server/modules/shop/GameOver.Shop.Infrastructure/Data/Migrations/Any.cs", "")]
    [TestCase(AnyFile, "// <auto-generated />\n")]
    public void MemberOrderViolations_ReturnsNone_WhenCodeIsGenerated(string path, string header)
    {
        // Act
        var violations = CodeRules.MemberOrderViolations([(path, header + Source(PrivateMethod, PublicMethod))]);

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void MemberOrderViolations_ReportsFile_WhenSourceDoesNotParse()
    {
        // Act
        var violations = CodeRules.MemberOrderViolations([(AnyFile, "class Sample\n{\npublic void (\n}")]);

        // Assert
        var violation = violations.ShouldHaveSingleItem();
        violation.Project.ShouldStartWith(AnyFile + ":");
        violation.Detail.ShouldStartWith("does not parse: ");
    }

    private static IReadOnlyList<Violation> Check(params string[] members) =>
        CodeRules.MemberOrderViolations([(AnyFile, Source(members))]);

    private static string Source(params string[] members) =>
        "partial class Sample\n{\n" + string.Join('\n', members) + "\n}";
}
