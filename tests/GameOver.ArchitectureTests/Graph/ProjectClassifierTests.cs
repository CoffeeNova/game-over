namespace GameOver.ArchitectureTests.Graph;

public sealed class ProjectClassifierTests
{
    private static IEnumerable<TestCaseData> KnownProjects()
    {
        yield return new TestCaseData("src/Server/Host/GameOver.Host", "GameOver.Host", new HostKind());
        yield return new TestCaseData(
            "src/Server/BuildingBlocks/GameOver.BuildingBlocks.Domain",
            "GameOver.BuildingBlocks.Domain",
            new BuildingBlockKind("Domain")
        );
        yield return new TestCaseData(
            "src/Server/Modules/Devices/GameOver.Devices.Api",
            "GameOver.Devices.Api",
            new ModuleLayerKind("Devices", "Api")
        );
        yield return new TestCaseData(
            "src/Shared/Policy/GameOver.Shared.Policy",
            "GameOver.Shared.Policy",
            new SharedKind("Policy")
        );
        yield return new TestCaseData("src/Web/Panel/GameOver.Web.Panel", "GameOver.Web.Panel", new WebKind("Panel"));
        yield return new TestCaseData(
            "src/Windows/GameOver.Windows.Agent",
            "GameOver.Windows.Agent",
            new WindowsLayerKind("Agent")
        );
    }

    private static IEnumerable<TestCaseData> OffPatternProjects()
    {
        yield return new TestCaseData(
            "src/Server/Modules/Devices/GameOver.Devices.Services",
            "GameOver.Devices.Services"
        );
        yield return new TestCaseData("src/Server/Modules/Devices/GameOver.Families.Api", "GameOver.Families.Api");
        yield return new TestCaseData("src/Tools/GameOver.Tools", "GameOver.Tools");
        yield return new TestCaseData("src/Windows/GameOver.Windows.Foo", "GameOver.Windows.Foo");
        yield return new TestCaseData(
            "src/Server/BuildingBlocks/GameOver.BuildingBlocks.Foo",
            "GameOver.BuildingBlocks.Foo"
        );
        yield return new TestCaseData("src/Server/Modules/Devices/GameOver.Devices.Api", "GameOver.Devices.Domain");
        yield return new TestCaseData("src/Server/Host/GameOver.Other", "GameOver.Other");
        yield return new TestCaseData("src/Shared/Policy/GameOver.Shared.Other", "GameOver.Shared.Other");
        yield return new TestCaseData("src/Web/Panel/GameOver.Web.Other", "GameOver.Web.Other");
        yield return new TestCaseData("tools/Server/Host/GameOver.Host", "GameOver.Host");
        yield return new TestCaseData("src/Windows/Extra/GameOver.Windows.Agent", "GameOver.Windows.Agent");
        yield return new TestCaseData("src/Server/Modules/Devices/GameOver.devices.Api", "GameOver.devices.Api");
    }

    [TestCaseSource(nameof(KnownProjects))]
    public void Classify_ReturnsExpectedKind_WhenPathAndNameMatch(string directory, string name, ProjectKind expected)
    {
        // Act
        var kind = ProjectClassifier.Classify(directory, name);

        // Assert
        kind.ShouldBe(expected);
    }

    [TestCaseSource(nameof(OffPatternProjects))]
    public void Classify_ReturnsUnknown_WhenNameOrPathIsOffPattern(string directory, string name)
    {
        // Act
        var kind = ProjectClassifier.Classify(directory, name);

        // Assert
        kind.ShouldBeOfType<UnknownKind>();
    }
}
