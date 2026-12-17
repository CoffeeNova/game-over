using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.UnitTests.Devices;

[TestFixture]
public sealed class ClientVersionsTests
{
    [Test]
    public void Validate_ReturnsValid_WhenValuesAreValid()
    {
        // Arrange
        const string OsVersion = "Microsoft Windows NT 10.0.26100.0";
        const string ClientVersion = "1.2.3-beta.1+abc";

        // Act
        var result = ClientVersions.Validate(OsVersion, ClientVersion);

        // Assert
        result.Value.ShouldBeOfType<ClientVersionsValid>();
    }

    [TestCase(null, TestName = "Validate_ReturnsError_WhenOsVersionIsNull")]
    [TestCase("", TestName = "Validate_ReturnsError_WhenOsVersionIsEmpty")]
    [TestCase(" ", TestName = "Validate_ReturnsError_WhenOsVersionOnlySpaces")]
    [TestCase(
        "Windows 11 (\u041D\u043E\u0443\u0442\u0431\u0443\u043A)",
        TestName = "Validate_ReturnsError_WhenOsVersionHasCyrillic"
    )]
    [TestCase("Windows\u202e11", TestName = "Validate_ReturnsError_WhenOsVersionHasBidiCharacter")]
    [TestCase("Win\u0007dows", TestName = "Validate_ReturnsError_WhenOsVersionHasControlCharacter")]
    [TestCase("Windows\n", TestName = "Validate_ReturnsError_WhenOsVersionHasTrailingNewline")]
    public void Validate_ReturnsError_WhenOsVersionIsInvalid(string? osVersion)
    {
        // Arrange
        const string ClientVersion = "1.0";

        // Act
        var result = ClientVersions.Validate(osVersion, ClientVersion);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("1.0-\u0432\u0435\u0440\u0441\u0438\u044F")]
    [TestCase("1.0\u202e")]
    [TestCase("1.0\u0007")]
    [TestCase("1.0\n")]
    public void Validate_ReturnsError_WhenClientVersionIsInvalid(string? clientVersion)
    {
        // Arrange
        const string OsVersion = "Windows";

        // Act
        var result = ClientVersions.Validate(OsVersion, clientVersion);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Validate_ReturnsError_WhenOsVersionIsTooLong()
    {
        // Arrange
        var osVersion = new string('a', 101);

        // Act
        var result = ClientVersions.Validate(osVersion, "1.0");

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Validate_ReturnsError_WhenClientVersionIsTooLong()
    {
        // Arrange
        var clientVersion = new string('a', 51);

        // Act
        var result = ClientVersions.Validate("Windows", clientVersion);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Validate_ReturnsValid_WhenValuesHaveMaximumLength()
    {
        // Arrange
        var osVersion = new string('a', 100);
        var clientVersion = new string('1', 50);

        // Act
        var result = ClientVersions.Validate(osVersion, clientVersion);

        // Assert
        result.Value.ShouldBeOfType<ClientVersionsValid>();
    }

    [TestCase("a", "1")]
    [TestCase(" A.()_+-9 ", " z.()_+-0 ")]
    public void Validate_ReturnsValid_WhenValuesUseAllowedCharacters(string osVersion, string clientVersion)
    {
        // Act
        var result = ClientVersions.Validate(osVersion, clientVersion);

        // Assert
        result.Value.ShouldBeOfType<ClientVersionsValid>();
    }
}
