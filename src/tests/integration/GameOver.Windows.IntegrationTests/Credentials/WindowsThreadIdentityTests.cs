using System.Security.Principal;
using GameOver.Windows.Infrastructure.Credentials;

namespace GameOver.Windows.IntegrationTests.Credentials;

public class WindowsThreadIdentityTests
{
    [Test]
    public void IsImpersonating_ReturnsFalse_WhenThreadUsesProcessIdentity()
    {
        // Act
        var impersonating = new WindowsThreadIdentity().IsImpersonating;

        // Assert
        impersonating.ShouldBeFalse();
    }

    [Test]
    public void IsImpersonating_ReturnsTrue_WhenThreadImpersonates()
    {
        // Arrange
        using var current = WindowsIdentity.GetCurrent();

        // Act
        var impersonating = WindowsIdentity.RunImpersonated(current.AccessToken, () =>
            new WindowsThreadIdentity().IsImpersonating
        );

        // Assert
        impersonating.ShouldBeTrue();
    }
}
