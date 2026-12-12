using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Infrastructure.IdentityProvider;
using Microsoft.Extensions.Hosting;

namespace GameOver.Identity.IntegrationTests.Parents;

public sealed class IdentityProviderOptionsValidatorTests
{
    [TestCase("http://identity-proxy:8080", "Development")]
    [TestCase("http://identity-proxy:8080", "Testing")]
    [TestCase("https://identity-proxy:8080/", "Development")]
    public void Validate_Succeeds_WhenBackchannelIsOriginInLocalEnvironment(string backchannel, string environment)
    {
        // Act
        var result = Validate(backchannel, environment, authority: "http://localhost:8080");

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [TestCase("http://identity-proxy:8080", "Production")]
    [TestCase("https://identity-proxy:8080", "Production")]
    [TestCase("http://identity-proxy:8080", "Staging")]
    public void Validate_Fails_WhenBackchannelIsSetOutsideLocalEnvironment(string backchannel, string environment)
    {
        // Act
        var result = Validate(backchannel, environment, authority: "https://idp.example");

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
        var result = Validate(backchannel, "Development", authority: "http://localhost:8080");

        // Assert
        result.Failed.ShouldBeTrue();
        result.Failures.ShouldContain(failure => failure.Contains("BackchannelAddress"));
    }

    [Test]
    public void Validate_Succeeds_WhenBackchannelIsUnsetInProduction()
    {
        // Act
        var result = Validate(backchannel: null, "Production", authority: "https://idp.example");

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(
        string? backchannel,
        string environment,
        string authority
    )
    {
        var hostEnvironment = Substitute.For<IHostEnvironment>();
        hostEnvironment.EnvironmentName.Returns(environment);
        var options = new IdentityProviderOptions
        {
            Authority = new Uri(authority),
            Audience = "audience",
            ParentClientId = "client",
            BackchannelAddress = backchannel is null ? null : new Uri(backchannel),
        };
        return new IdentityProviderOptionsValidator(hostEnvironment).Validate(name: null, options);
    }
}
