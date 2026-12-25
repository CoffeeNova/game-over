using System.Security.Claims;
using GameOver.Web.Host.Provider;
using GameOver.Web.Host.Sessions;
using Microsoft.AspNetCore.Authentication;

namespace GameOver.Web.Host.UnitTests.Sessions;

public sealed class PanelSessionTests
{
    private static readonly SessionTokens _tokens = new(
        "access",
        "refresh",
        "id",
        new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero)
    );

    [TestCase("sub")]
    [TestCase("session_id")]
    public void Read_ReturnsNull_WhenClaimIsMissing(string claim)
    {
        // Act
        var session = PanelSession.Read(Principal(without: claim), Properties());

        // Assert
        session.ShouldBeNull();
    }

    [TestCase("access_token")]
    [TestCase("refresh_token")]
    [TestCase("id_token")]
    [TestCase("expires_at")]
    public void Read_ReturnsNull_WhenTokenIsMissing(string token)
    {
        // Arrange
        var properties = Properties();
        properties.StoreTokens([.. properties.GetTokens().Where(stored => stored.Name != token)]);

        // Act
        var session = PanelSession.Read(Principal(), properties);

        // Assert
        session.ShouldBeNull();
    }

    [Test]
    public void Read_ReturnsNull_WhenExpiryIsNotATime()
    {
        // Arrange
        var properties = Properties();
        properties.UpdateTokenValue("expires_at", "soon");

        // Act
        var session = PanelSession.Read(Principal(), properties);

        // Assert
        session.ShouldBeNull();
    }

    [Test]
    public void Read_ReturnsStoredTokens_WhenPropertiesWereStored()
    {
        // Act
        var session = PanelSession.Read(Principal(), Properties());

        // Assert
        session.ShouldBe(new PanelSession("session-1", "parent-1", _tokens));
    }

    [Test]
    public void ToString_ContainsNoPrivateValue_WhenSessionIsPrinted()
    {
        // Arrange
        var session = new PanelSession("session-1", "parent-1", _tokens);

        // Act
        var text = $"{session} {session.Tokens}";

        // Assert
        text.ShouldNotContain("parent-1");
        text.ShouldNotContain("refresh");
    }

    private static AuthenticationProperties Properties()
    {
        var properties = new AuthenticationProperties();
        properties.Store(_tokens);
        return properties;
    }

    private static ClaimsPrincipal Principal(string? without = null)
    {
        Claim[] claims = [new("sub", "parent-1"), new("given_name", "Anna"), new("session_id", "session-1")];
        return new ClaimsPrincipal(new ClaimsIdentity(claims.Where(claim => claim.Type != without), "test"));
    }
}
