using GameOver.Shared.Contracts.Identity.Registration;

namespace GameOver.Host.IntegrationTests.Identity;

public sealed class RegisterParentRequestTests
{
    [Test]
    public void ToString_OmitsEmailAndPassword_WhenRecordHasValues()
    {
        // Arrange
        var request = new RegisterParentRequest("parent@example.com", "secret-value-1");

        // Act
        var text = request.ToString();

        // Assert
        text.ShouldNotContain("parent@example.com");
        text.ShouldNotContain("secret-value-1");
    }
}
