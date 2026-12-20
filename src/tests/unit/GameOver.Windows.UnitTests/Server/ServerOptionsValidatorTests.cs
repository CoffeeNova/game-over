using GameOver.Windows.Application.Server;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.UnitTests.Server;

public class ServerOptionsValidatorTests
{
    [TestCase("https://api.example.org")]
    [TestCase("https://api.example.org/")]
    [TestCase("https://api.example.org:8443")]
    [TestCase("HTTPS://Api.Example.org")]
    public void Validate_Succeeds_WhenAddressIsHttpsOrigin(string address)
    {
        // Act
        var result = Validate(address, ServerAddressPolicy.HttpsOnly);

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [TestCase("http://localhost:5080")]
    [TestCase("http://192.168.1.10:5080")]
    public void Validate_Succeeds_WhenHttpIsAllowed(string address)
    {
        // Act
        var result = Validate(address, ServerAddressPolicy.AllowHttp);

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_Fails_WhenAddressIsMissing(string? address) => AssertFails(address);

    [Test]
    public void Validate_Fails_WhenAddressIsRelative() => AssertFails("/api");

    [Test]
    public void Validate_Fails_WhenAddressIsMalformed() => AssertFails("https://");

    [Test]
    public void Validate_Fails_WhenHttpIsNotAllowed() =>
        AssertFails("http://localhost:5080", ServerAddressPolicy.HttpsOnly);

    [TestCase("ftp://example.org")]
    [TestCase("file:///c:/x")]
    public void Validate_Fails_WhenSchemeIsNotHttp(string address) => AssertFails(address);

    [Test]
    public void Validate_Fails_WhenAddressHasPath() => AssertFails("https://example.org/api");

    [Test]
    public void Validate_Fails_WhenAddressHasQuery() => AssertFails("https://example.org/?a=1");

    [Test]
    public void Validate_Fails_WhenAddressHasFragment() => AssertFails("https://example.org/#x");

    [Test]
    public void Validate_Fails_WhenAddressHasUserInfo() => AssertFails("https://user@example.org");

    private static void AssertFails(string? address, ServerAddressPolicy policy = ServerAddressPolicy.AllowHttp)
    {
        // Act
        var result = Validate(address, policy);

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Server:BaseUrl");
    }

    private static ValidateOptionsResult Validate(string? address, ServerAddressPolicy policy) =>
        new ServerOptionsValidator(policy).Validate(null, new ServerOptions { BaseUrl = address });
}
