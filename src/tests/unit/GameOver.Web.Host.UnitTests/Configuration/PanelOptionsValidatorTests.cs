using GameOver.Web.Host.Configuration;

namespace GameOver.Web.Host.UnitTests.Configuration;

public sealed class PanelOptionsValidatorTests
{
    [TestCase("http://localhost:5090")]
    [TestCase("http://127.0.0.1:5090")]
    [TestCase("https://panel.test")]
    [TestCase("https://panel.test:8443")]
    public void Validate_Succeeds_WhenValueIsAnOrigin(string origin)
    {
        // Act
        var result = new PanelOptionsValidator().Validate(name: null, new PanelOptions { Origin = origin });

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("panel.test")]
    [TestCase("https://panel.test/")]
    [TestCase("https://panel.test/x")]
    [TestCase("https://panel.test?x=1")]
    [TestCase("https://user@panel.test")]
    [TestCase("https://panel.test:443")]
    [TestCase("https://Panel.test")]
    [TestCase("http://panel.test")]
    [TestCase("ftp://panel.test")]
    public void Validate_Fails_WhenValueIsNotASecureOrigin(string? origin)
    {
        // Act
        var result = new PanelOptionsValidator().Validate(name: null, new PanelOptions { Origin = origin! });

        // Assert
        result.Failures.ShouldNotBeNull().ShouldHaveSingleItem().ShouldContain("Panel:Origin");
    }
}
