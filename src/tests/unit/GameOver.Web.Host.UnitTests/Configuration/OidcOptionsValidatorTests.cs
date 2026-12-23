using GameOver.Web.Host.Configuration;
using Microsoft.Extensions.Options;

namespace GameOver.Web.Host.UnitTests.Configuration;

public sealed class OidcOptionsValidatorTests
{
    private const string Secret = "secret-5b1f";

    [Test]
    public void Validate_Succeeds_WhenValuesAreLocal()
    {
        // Act
        var result = Validate();

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public void Validate_Succeeds_WhenAuthorityIsHttpsAndInsecureHttpIsNotAllowed()
    {
        // Act
        var result = Validate(authority: "https://id.test", allowInsecureHttp: false);

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("/relative")]
    [TestCase("ftp://id.test")]
    public void Validate_Fails_WhenAuthorityIsNotAnHttpAddress(string? authority)
    {
        // Act
        var result = Validate(authority: authority);

        // Assert
        AssertFails(result, "Oidc:Authority");
    }

    [Test]
    public void Validate_Fails_WhenAuthorityIsHttpAndInsecureHttpIsNotAllowed()
    {
        // Act
        var result = Validate(allowInsecureHttp: false);

        // Assert
        AssertFails(result, "Oidc:Authority");
    }

    [TestCase(null)]
    [TestCase("")]
    public void Validate_Fails_WhenClientIdIsMissing(string? clientId)
    {
        // Act
        var result = Validate(clientId: clientId);

        // Assert
        AssertFails(result, "Oidc:ClientId");
    }

    [TestCase(null)]
    [TestCase("")]
    public void Validate_Fails_WhenClientSecretIsMissing(string? clientSecret)
    {
        // Act
        var result = Validate(clientSecret: clientSecret);

        // Assert
        AssertFails(result, "Oidc:ClientSecret");
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("scope other")]
    public void Validate_Fails_WhenAudienceScopeIsNotOneScope(string? audienceScope)
    {
        // Act
        var result = Validate(audienceScope: audienceScope);

        // Assert
        AssertFails(result, "Oidc:AudienceScope");
    }

    private static void AssertFails(ValidateOptionsResult result, string key)
    {
        result.Failures.ShouldNotBeNull().ShouldHaveSingleItem().ShouldContain(key);
        result.FailureMessage.ShouldNotBeNull().ShouldNotContain(Secret);
    }

    private static ValidateOptionsResult Validate(
        string? authority = "http://localhost:8080",
        string? clientId = "web-panel",
        string? clientSecret = Secret,
        string? audienceScope = "urn:test:audience",
        bool allowInsecureHttp = true
    )
    {
        // Configuration binding ignores `required` and leaves a missing value null.
        var options = new OidcOptions
        {
            Authority = authority!,
            ClientId = clientId!,
            ClientSecret = clientSecret!,
            AudienceScope = audienceScope!,
            AllowInsecureHttp = allowInsecureHttp,
        };
        return new OidcOptionsValidator().Validate(name: null, options);
    }
}
