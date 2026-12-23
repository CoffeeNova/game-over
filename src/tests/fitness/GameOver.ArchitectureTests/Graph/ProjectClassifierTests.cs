namespace GameOver.ArchitectureTests.Graph;

public sealed class ProjectClassifierTests
{
    private static IEnumerable<TestCaseData> KnownProjects()
    {
        yield return new TestCaseData("server/host/GameOver.Host", "GameOver.Host", new HostKind());
        yield return new TestCaseData(
            "server/building-blocks/GameOver.BuildingBlocks.Domain",
            "GameOver.BuildingBlocks.Domain",
            new BuildingBlockKind("Domain")
        );
        yield return new TestCaseData(
            "server/modules/devices/GameOver.Devices.Api",
            "GameOver.Devices.Api",
            new ModuleLayerKind("Devices", "Api")
        );
        yield return new TestCaseData(
            "server/modules/audit-log/GameOver.AuditLog.Api",
            "GameOver.AuditLog.Api",
            new ModuleLayerKind("AuditLog", "Api")
        );
        yield return new TestCaseData(
            "shared/policy/GameOver.Shared.Policy",
            "GameOver.Shared.Policy",
            new SharedKind("Policy")
        );
        yield return new TestCaseData("web/panel/GameOver.Web.Panel", "GameOver.Web.Panel", new WebKind("Panel"));
        yield return new TestCaseData("web/host/GameOver.Web.Host", "GameOver.Web.Host", new WebKind("Host"));
        yield return new TestCaseData(
            "windows/GameOver.Windows.Agent",
            "GameOver.Windows.Agent",
            new WindowsLayerKind("Agent")
        );
    }

    private static IEnumerable<TestCaseData> OffPatternProjects()
    {
        yield return new TestCaseData("server/modules/devices/GameOver.Devices.Services", "GameOver.Devices.Services");
        yield return new TestCaseData("server/modules/devices/GameOver.Families.Api", "GameOver.Families.Api");
        yield return new TestCaseData("tools/GameOver.Tools", "GameOver.Tools");
        yield return new TestCaseData("windows/GameOver.Windows.Foo", "GameOver.Windows.Foo");
        yield return new TestCaseData(
            "server/building-blocks/GameOver.BuildingBlocks.Foo",
            "GameOver.BuildingBlocks.Foo"
        );
        yield return new TestCaseData("server/modules/devices/GameOver.Devices.Api", "GameOver.Devices.Domain");
        yield return new TestCaseData("server/host/GameOver.Other", "GameOver.Other");
        yield return new TestCaseData("shared/policy/GameOver.Shared.Other", "GameOver.Shared.Other");
        yield return new TestCaseData("web/panel/GameOver.Web.Other", "GameOver.Web.Other");
        yield return new TestCaseData("tools/server/host/GameOver.Host", "GameOver.Host");
        yield return new TestCaseData("windows/extra/GameOver.Windows.Agent", "GameOver.Windows.Agent");
        yield return new TestCaseData("server/modules/devices/GameOver.devices.Api", "GameOver.devices.Api");
        yield return new TestCaseData("server/modules/Devices/GameOver.Devices.Api", "GameOver.Devices.Api");
        yield return new TestCaseData("server/modules/auditlog/GameOver.AuditLog.Api", "GameOver.AuditLog.Api");
        yield return new TestCaseData(
            "server/BuildingBlocks/GameOver.BuildingBlocks.Domain",
            "GameOver.BuildingBlocks.Domain"
        );
        yield return new TestCaseData("Server/host/GameOver.Host", "GameOver.Host");
        yield return new TestCaseData("shared/Policy/GameOver.Shared.Policy", "GameOver.Shared.Policy");
        yield return new TestCaseData("Windows/GameOver.Windows.Agent", "GameOver.Windows.Agent");
        yield return new TestCaseData("src/server/host/GameOver.Host", "GameOver.Host");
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
