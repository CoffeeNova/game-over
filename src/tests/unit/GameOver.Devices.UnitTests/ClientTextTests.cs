using GameOver.Devices.Domain;

namespace GameOver.Devices.UnitTests;

[TestFixture]
public sealed class ClientTextTests
{
    [Test]
    public void Validate_ReturnsNull_WhenValuesAreValid()
    {
        // Arrange
        const string OsVersion = "Microsoft Windows NT 10.0.26100.0";
        const string ClientVersion = "1.2.3-beta.1+abc";

        // Act
        var result = ClientText.Validate(OsVersion, ClientVersion);

        // Assert
        result.ShouldBeNull();
    }

    [TestCase(null, TestName = "Validate_ReturnsError_WhenOsVersionIsNull")]
    [TestCase("", TestName = "Validate_ReturnsError_WhenOsVersionIsEmpty")]
    [TestCase(" ", TestName = "Validate_ReturnsError_WhenOsVersionOnlySpaces")]
    [TestCase("Windows 11 (Ноутбук)", TestName = "Validate_ReturnsError_WhenOsVersionHasCyrillic")]
    [TestCase("Windows\u202e11", TestName = "Validate_ReturnsError_WhenOsVersionHasBidiCharacter")]
    [TestCase("Win\u0007dows", TestName = "Validate_ReturnsError_WhenOsVersionHasControlCharacter")]
    [TestCase("Windows\n", TestName = "Validate_ReturnsError_WhenOsVersionHasTrailingNewline")]
    public void Validate_ReturnsError_WhenOsVersionIsInvalid(string? osVersion)
    {
        // Arrange
        const string ClientVersion = "1.0";

        // Act
        var result = ClientText.Validate(osVersion, ClientVersion);

        // Assert
        result.ShouldNotBeNull();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("1.0-версия")]
    [TestCase("1.0\u202e")]
    [TestCase("1.0\u0007")]
    [TestCase("1.0\n")]
    public void Validate_ReturnsError_WhenClientVersionIsInvalid(string? clientVersion)
    {
        // Arrange
        const string OsVersion = "Windows";

        // Act
        var result = ClientText.Validate(OsVersion, clientVersion);

        // Assert
        result.ShouldNotBeNull();
    }

    [Test]
    public void Validate_ReturnsError_WhenOsVersionIsTooLong()
    {
        // Arrange
        var osVersion = new string('a', 101);

        // Act
        var result = ClientText.Validate(osVersion, "1.0");

        // Assert
        result.ShouldNotBeNull();
    }

    [Test]
    public void Validate_ReturnsError_WhenClientVersionIsTooLong()
    {
        // Arrange
        var clientVersion = new string('a', 51);

        // Act
        var result = ClientText.Validate("Windows", clientVersion);

        // Assert
        result.ShouldNotBeNull();
    }

    [Test]
    public void Validate_ReturnsNull_WhenValuesHaveMaximumLength()
    {
        // Arrange
        var osVersion = new string('a', 100);
        var clientVersion = new string('1', 50);

        // Act
        var result = ClientText.Validate(osVersion, clientVersion);

        // Assert
        result.ShouldBeNull();
    }

    [TestCase("a", "1")]
    [TestCase(" A.()_+-9 ", " z.()_+-0 ")]
    public void Validate_ReturnsNull_WhenValuesUseAllowedCharacters(string osVersion, string clientVersion)
    {
        // Act
        var result = ClientText.Validate(osVersion, clientVersion);

        // Assert
        result.ShouldBeNull();
    }
}
