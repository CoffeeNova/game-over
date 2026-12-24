using GameOver.Server.E2ETests.Scenarios;

namespace GameOver.Server.E2ETests.Checks;

public sealed class StackRequirementTests
{
    // A public test method cannot take the internal enum, so the expected decision is text.
    [TestCase(null, "true", "Run")]
    [TestCase(null, null, "Run")]
    [TestCase("down", null, "Skip")]
    [TestCase("down", "false", "Skip")]
    [TestCase("down", "true", "Fail")]
    public void Decide_ReturnsExpected_WhenStackStateIsGiven(
        string? unavailableReason,
        string? gitHubActions,
        string expected
    )
    {
        // Act
        var decision = StackRequirement.Decide(unavailableReason, gitHubActions);

        // Assert
        decision.ToString().ShouldBe(expected);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("false")]
    public void FindMissingOptIn_NamesVariable_WhenRunIsNotRequested(string? value)
    {
        // Act
        var reason = StackRequirement.FindMissingOptIn(value);

        // Assert
        reason.ShouldNotBeNull();
        reason.ShouldContain("E2E_RUN=true");
    }

    [Test]
    public void FindMissingOptIn_ReturnsNull_WhenRunIsRequested()
    {
        // Act
        var reason = StackRequirement.FindMissingOptIn("true");

        // Assert
        reason.ShouldBeNull();
    }
}
