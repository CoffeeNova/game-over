using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Infrastructure.IdentityProvider;

namespace GameOver.Identity.IntegrationTests.Parents;

public sealed class IdentityProviderOptionsValidatorTests
{
    [TestCase("http://identity-proxy:8080")]
    [TestCase("https://identity-proxy:8080/")]
    public void Validate_Succeeds_WhenBackchannelIsOriginAndInsecureHttpIsAllowed(string backchannel)
    {
        // Act
        var result = Validate(backchannel, allowInsecureHttp: true, authority: "http://localhost:8080");

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [TestCase("http://identity-proxy:8080")]
    [TestCase("https://identity-proxy:8080")]
    public void Validate_Fails_WhenBackchannelIsSetAndInsecureHttpIsNotAllowed(string backchannel)
    {
        // Act
        var result = Validate(backchannel, allowInsecureHttp: false, authority: "https://idp.example");

        // Assert
        result.Failed.ShouldBeTrue();
        result.Failures.ShouldContain(failure => failure.Contains("BackchannelAddress"));
    }

    [TestCase("http://identity-proxy:8080/path")]
    [TestCase("http://identity-proxy:8080/?x=1")]
    [TestCase("http://identity-proxy:8080/#fragment")]
    [TestCase("http://user:password@identity-proxy:8080")]
    public void Validate_Fails_WhenBackchannelIsNotAnOrigin(string backchannel)
    {
        // Act
        var result = Validate(backchannel, allowInsecureHttp: true, authority: "http://localhost:8080");

        // Assert
        result.Failed.ShouldBeTrue();
        result.Failures.ShouldContain(failure => failure.Contains("BackchannelAddress"));
    }

    [Test]
    public void Validate_Succeeds_WhenBackchannelIsUnsetAndInsecureHttpIsNotAllowed()
    {
        // Act
        var result = Validate(backchannel: null, allowInsecureHttp: false, authority: "https://idp.example");

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public void Validate_Fails_WhenAuthorityIsHttpAndInsecureHttpIsNotAllowed()
    {
        // Act
        var result = Validate(backchannel: null, allowInsecureHttp: false, authority: "http://localhost:8080");

        // Assert
        result.Failed.ShouldBeTrue();
        result.Failures.ShouldContain(failure => failure.Contains("AllowInsecureHttp"));
    }

    [Test]
    public void Validate_Succeeds_WhenAuthorityIsHttpAndInsecureHttpIsAllowed()
    {
        // Act
        var result = Validate(backchannel: null, allowInsecureHttp: true, authority: "http://localhost:8080");

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(
        string? backchannel,
        bool allowInsecureHttp,
        string authority
    )
    {
        var options = new IdentityProviderOptions
        {
            Authority = new Uri(authority),
            Audience = "audience",
            ParentClientId = "client",
            AllowInsecureHttp = allowInsecureHttp,
            BackchannelAddress = backchannel is null ? null : new Uri(backchannel),
        };
        return new IdentityProviderOptionsValidator().Validate(name: null, options);
    }
}
