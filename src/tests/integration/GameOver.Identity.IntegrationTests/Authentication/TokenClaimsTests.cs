using System.Security.Claims;
using GameOver.Identity.Api.Authentication;
using GameOver.Identity.Application.IdentityProvider;

namespace GameOver.Identity.IntegrationTests.Authentication;

public sealed class TokenClaimsTests
{
    private const string Issuer = "https://issuer.test";

    [Test]
    public void ToProviderAccount_ReturnsAccount_WhenIssuerAndSubjectAreSingle()
    {
        // Arrange
        var principal = Principal(("iss", Issuer), ("sub", "subject"));

        // Act
        var account = principal.ToProviderAccount();

        // Assert
        account.ShouldBe(new ProviderAccount(Issuer, "subject"));
    }

    [Test]
    public void ToProviderAccount_ReturnsNull_WhenSubjectHasUpperCaseVariantBeforeIt()
    {
        // Arrange
        var principal = Principal(("iss", Issuer), ("SUB", "victim"), ("sub", "subject"));

        // Act
        var account = principal.ToProviderAccount();

        // Assert
        account.ShouldBeNull();
    }

    [Test]
    public void ToProviderAccount_ReturnsNull_WhenIssuerHasUpperCaseVariantBeforeIt()
    {
        // Arrange
        var principal = Principal(("ISS", "https://other.test"), ("iss", Issuer), ("sub", "subject"));

        // Act
        var account = principal.ToProviderAccount();

        // Assert
        account.ShouldBeNull();
    }

    [Test]
    public void ToProviderAccount_ReturnsNull_WhenOnlyUpperCaseSubjectIsPresent()
    {
        // Arrange
        var principal = Principal(("iss", Issuer), ("SUB", "subject"));

        // Act
        var account = principal.ToProviderAccount();

        // Assert
        account.ShouldBeNull();
    }

    [TestCase("sub")]
    [TestCase("iss")]
    [TestCase("SUB")]
    [TestCase("ISS")]
    public void ToProviderAccount_ReturnsNull_WhenClaimIsDuplicated(string type)
    {
        // Arrange
        var principal = Principal(("iss", Issuer), ("sub", "subject"), (type, "second"));

        // Act
        var account = principal.ToProviderAccount();

        // Assert
        account.ShouldBeNull();
    }

    private static ClaimsPrincipal Principal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(claim => new Claim(claim.Type, claim.Value)), "test"));
}
