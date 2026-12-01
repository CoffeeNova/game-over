using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed class HandlerRulesTests
{
    private const string Root = FixtureArchitecture.HandlerRoot;
    private const string Handler = $"{Root}.Orders.Application.PlaceOrderHandler";

    private static readonly string[] _brokenFixtures =
    [
        $"{Root}.Invoices.Application.InvoiceCaller",
        $"{Root}.Invoices.Application.NestedHolder+Inner",
        $"{Root}.Invoices.Application.GenericHolder",
        $"{Root}.Host.HandWrittenRegistration",
        $"{Root}.Host.OtherGeneratorRegistration",
    ];

    private static string RealHostAssembly =>
        RealGraph.Value.Projects.Values.Single(project => project.Kind is HostKind).Name;

    [Test]
    public void HandlerReferenceViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = CodeRules.HandlerReferenceViolations(
            ServerArchitecture.Instance,
            "GameOver",
            RealHostAssembly
        );

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void HandlerReferences_ExemptsGeneratedRegistration_WhenRealCodeIsScanned()
    {
        // Act
        var references = CodeRules.HandlerReferences(ServerArchitecture.Instance, "GameOver", RealHostAssembly);

        // Assert
        references.ShouldContain(reference =>
            reference.Exempt && reference.Handler == "GameOver.Devices.Application.Diagnostics.Ping.PingHandler"
        );
    }

    [TestCaseSource(nameof(_brokenFixtures))]
    public void HandlerReferenceViolations_ReportsType_WhenFixtureReferencesHandlerOutsideItsModule(string fixtureType)
    {
        // Act
        var violations = CodeRules.HandlerReferenceViolations(
            FixtureArchitecture.Instance,
            Root,
            FixtureArchitecture.HostAssemblyName
        );

        // Assert
        violations.Select(violation => violation.Project).ShouldContain(fixtureType);
    }

    [Test]
    public void HandlerReferenceViolations_ReportsOnlyBrokenFixtures_WhenFixturesAreScanned()
    {
        // Act
        var violations = CodeRules.HandlerReferenceViolations(
            FixtureArchitecture.Instance,
            Root,
            FixtureArchitecture.HostAssemblyName
        );

        // Assert
        violations.Select(violation => violation.Project).Distinct().Order().ShouldBe(_brokenFixtures.Order());
    }

    [Test]
    public void HandlerReferences_ExemptsGeneratedTypesAndNestedTypes_WhenFixturesAreScanned()
    {
        // Act
        var references = CodeRules.HandlerReferences(
            FixtureArchitecture.Instance,
            Root,
            FixtureArchitecture.HostAssemblyName
        );

        // Assert
        var exempt = references
            .Where(reference => reference.Exempt && reference.Handler == Handler)
            .Select(reference => reference.Origin);
        exempt.Order().ShouldBe([$"{Root}.Host.GeneratedRegistration", $"{Root}.Host.GeneratedWithNested+Inner"]);
    }
}
