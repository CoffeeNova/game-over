using GameOver.Web.Host.Configuration;

namespace GameOver.Web.Host.UnitTests.Configuration;

public sealed class ApiOptionsValidatorTests
{
    [TestCase("http://localhost:5080", true)]
    [TestCase("https://api.test", false)]
    [TestCase("https://api.test/", false)]
    public void Validate_Succeeds_WhenValueIsAnAllowedOrigin(string baseAddress, bool allowInsecureHttp)
    {
        // Arrange
        var options = new ApiOptions { BaseAddress = baseAddress, AllowInsecureHttp = allowInsecureHttp };

        // Act
        var result = new ApiOptionsValidator().Validate(name: null, options);

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [TestCase(null, true)]
    [TestCase("", true)]
    [TestCase("api.test", true)]
    [TestCase("ftp://api.test", true)]
    [TestCase("https://api.test/v1", true)]
    [TestCase("https://api.test/?x=1", true)]
    [TestCase("https://user@api.test", true)]
    [TestCase("http://localhost:5080", false)]
    public void Validate_Fails_WhenValueIsNotAnAllowedOrigin(string? baseAddress, bool allowInsecureHttp)
    {
        // Arrange
        var options = new ApiOptions { BaseAddress = baseAddress!, AllowInsecureHttp = allowInsecureHttp };

        // Act
        var result = new ApiOptionsValidator().Validate(name: null, options);

        // Assert
        result.Failures.ShouldNotBeNull().ShouldHaveSingleItem().ShouldContain("Api:BaseAddress");
    }
}
