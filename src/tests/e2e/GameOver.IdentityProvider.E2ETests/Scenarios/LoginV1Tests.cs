using System.Net;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

public sealed class LoginV1Tests : IdentityProviderTest
{
    [Test]
    public async Task SRV_IDP_03_GetLoginV1_ReturnsForbidden_WhenProxyIsConfigured()
    {
        // Arrange
        var uri = new Uri(E2EStack.Settings.Authority, "/ui/login/login");

        // Act
        using var response = await E2EStack.Http.GetAsync(uri, TestContext.CurrentContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
