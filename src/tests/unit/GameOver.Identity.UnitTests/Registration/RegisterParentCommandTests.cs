using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Identity.Application.Registration.RegisterParent;

namespace GameOver.Identity.UnitTests.Registration;

public class RegisterParentCommandTests
{
    [Test]
    public void ToString_OmitsEmailAndPassword_WhenRecordHasValues()
    {
        // Arrange
        var command = new RegisterParentCommand("parent@example.com", "secret-value-1", Locale.Default);

        // Act
        var text = command.ToString();

        // Assert
        text.ShouldNotContain("parent@example.com");
        text.ShouldNotContain("secret-value-1");
    }
}
