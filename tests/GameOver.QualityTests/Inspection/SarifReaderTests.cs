namespace GameOver.QualityTests.Inspection;

[TestFixture]
public class SarifReaderTests
{
    [Test]
    public void ReadWarningsAndErrors_ReturnsOnlyWarningsAndErrors_WhenReportContainsAllLevels()
    {
        // Arrange
        var json = Report(Result("A", "error"), Result("B", "warning"), Result("C", "note"), Result("D", "none"));

        // Act
        var findings = SarifReader.ReadWarningsAndErrors(json);

        // Assert
        findings.Select(finding => finding.RuleId).ShouldBe(["A", "B"]);
    }

    [Test]
    public void ReadWarningsAndErrors_MapsLocationAndMessage_WhenResultHasLocation()
    {
        // Arrange
        var json = Report(
            Result("CheckNamespace", "warning", "src/Server/Foo.cs", 42, "Namespace does not match folder")
        );

        // Act
        var finding = SarifReader.ReadWarningsAndErrors(json).ShouldHaveSingleItem();

        // Assert
        finding.ShouldBe(
            new InspectionFinding(
                "CheckNamespace",
                "warning",
                "src/Server/Foo.cs",
                42,
                "Namespace does not match folder"
            )
        );
    }

    [Test]
    public void ReadWarningsAndErrors_ReturnsEmpty_WhenReportHasNoResults()
    {
        // Arrange
        var json = Report();

        // Act
        var findings = SarifReader.ReadWarningsAndErrors(json);

        // Assert
        findings.ShouldBeEmpty();
    }

    [Test]
    public void ReadWarningsAndErrors_ReturnsEmpty_WhenRunOmitsResults()
    {
        // Arrange
        const string Json = """{ "runs": [ { "tool": { "driver": { "name": "InspectCode" } } } ] }""";

        // Act
        var findings = SarifReader.ReadWarningsAndErrors(Json);

        // Assert
        findings.ShouldBeEmpty();
    }

    [Test]
    public void ReadWarningsAndErrors_Throws_WhenReportHasNoRuns()
    {
        // Arrange
        const string Json = """{ "version": "2.1.0" }""";

        // Act
        var act = () => SarifReader.ReadWarningsAndErrors(Json);

        // Assert: an empty or broken report must never be read as "no findings"
        act.ShouldThrow<InvalidDataException>();
    }

    private static string Report(params string[] results) =>
        $$"""{ "runs": [ { "results": [ {{string.Join(",", results)}} ] } ] }""";

    private static string Result(
        string ruleId,
        string level,
        string path = "src/File.cs",
        int line = 1,
        string message = "message"
    ) => $$"""
        {
          "ruleId": "{{ruleId}}",
          "level": "{{level}}",
          "message": { "text": "{{message}}" },
          "locations": [
            {
              "physicalLocation": {
                "artifactLocation": { "uri": "{{path}}" },
                "region": { "startLine": {{line}} }
              }
            }
          ]
        }
        """;
}
