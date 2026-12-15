using ArchUnitNET.Loader;

namespace GameOver.ArchitectureTests.Code;

public sealed class FamilyOwnedRulesTests
{
    private const string Root = "GameOver.FamilyOwnedFixtures.Domain";

    [Test]
    public void FamilyOwnedMarkerViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = CodeRules.FamilyOwnedMarkerViolations(ServerArchitecture.Instance, "GameOver");

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void FamilyOwnedMarkerViolations_ReportsOnlyUnmarkedDomainTypes_WhenFixturesAreScanned()
    {
        // Act
        var violations = CodeRules.FamilyOwnedMarkerViolations(FixtureArchitecture.Instance, "GameOver");

        // Assert
        violations
            .Select(violation => violation.Project)
            .Order()
            .ShouldBe([$"{Root}.EntityEvent", $"{Root}.UnmarkedEntity", $"{Root}.UnmarkedHolder+UnmarkedNested"]);
    }

    [Test]
    public void FamilyOwnedMarkerViolations_Throws_WhenArchitectureHasNoTypes()
    {
        // Arrange
        var empty = new ArchLoader().Build();

        // Act
        var act = () => CodeRules.FamilyOwnedMarkerViolations(empty, "GameOver");

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }

    [Test]
    public void FamilyRootViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = CodeRules.FamilyRootViolations(ServerArchitecture.Instance, "GameOver");

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void FamilyRootViolations_ReportsOnlyRootsOutsideFamiliesDomain_WhenFixturesAreScanned()
    {
        // Act
        var violations = CodeRules.FamilyRootViolations(FixtureArchitecture.Instance, "GameOver.FamilyOwnedFixtures");

        // Assert
        violations.Select(violation => violation.Project).ShouldBe([$"{Root}.MisplacedFamilyRoot"]);
    }

    [Test]
    public void FamilyRootViolations_Throws_WhenArchitectureHasNoTypes()
    {
        // Arrange
        var empty = new ArchLoader().Build();

        // Act
        var act = () => CodeRules.FamilyRootViolations(empty, "GameOver");

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }

    [TestCase("GameOver.Identity.Domain.Devices.DeviceIdentity", true)]
    [TestCase("GameOver.Identity.Domain.Devices.OtherIdentity", false)]
    [TestCase("GameOver.Families.Domain.Members.FamilyMember", false)]
    [TestCase("GameOver.Identity.Domain.Devices.DeviceIdentity+Nested", false)]
    public void IsFamilyOwnedExemption_MatchesOnlyDeviceIdentity_WhenTypeNameIsGiven(string typeFullName, bool expected)
    {
        // Act
        var result = CodeRules.IsFamilyOwnedExemption(typeFullName);

        // Assert
        result.ShouldBe(expected);
    }
}
