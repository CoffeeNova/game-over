using GameOver.Identity.Infrastructure.Accounts;

namespace GameOver.Identity.IntegrationTests.Accounts;

public sealed class ParentUserTests
{
    [Test]
    public void ToString_OmitsEmail_WhenUserHasEmailAndUserName()
    {
        // Arrange
        var user = new ParentUser { Email = "parent@example.com", UserName = "parent@example.com" };

        // Act
        var text = user.ToString();

        // Assert
        text.ShouldNotContain("parent@example.com");
        text.ShouldContain(user.Id.ToString());
    }
}
