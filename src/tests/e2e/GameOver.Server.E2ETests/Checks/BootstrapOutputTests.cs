using GameOver.Server.E2ETests.Provider;

namespace GameOver.Server.E2ETests.Checks;

public sealed class BootstrapOutputTests
{
    [Test]
    public void FindChanges_ReturnsEmpty_WhenEveryLineIsUnchanged()
    {
        // Arrange
        const string Output = "token lifetimes: unchanged\r\nlockout: unchanged\r\n\r\n";

        // Act
        var changes = BootstrapOutput.FindChanges(Output);

        // Assert
        changes.ShouldBeEmpty();
    }

    [Test]
    public void FindChanges_ReturnsLine_WhenObjectWasUpdated()
    {
        // Arrange
        const string Output = "token lifetimes: unchanged\nlockout: updated\n";

        // Act
        var changes = BootstrapOutput.FindChanges(Output);

        // Assert
        changes.ShouldBe(["lockout: updated"]);
    }
}
