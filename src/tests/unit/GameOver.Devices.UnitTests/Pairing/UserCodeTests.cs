using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.UnitTests.Pairing;

[TestFixture]
public sealed class UserCodeTests
{
    [TestCase("bcdf-ghjk")]
    [TestCase(" BCDF GHJK ")]
    [TestCase("b C-d F-g H-j K")]
    public void Parse_ReturnsCode_WhenInputHasLowerCaseDashAndSpaces(string input)
    {
        // Act
        var result = UserCode.Parse(input);

        // Assert
        var code = result.Value.ShouldBeOfType<UserCode>();
        code.Value.ShouldBe("BCDFGHJK");
        code.Display.ShouldBe("BCDF-GHJK");
    }

    [TestCase("BCDF-GHJA")]
    [TestCase("BCDF-GHJa")]
    public void Parse_ReturnsValidationError_WhenInputHasVowel(string input)
    {
        // Act
        var result = UserCode.Parse(input);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [TestCase("BCD-GHJK")]
    [TestCase("BCDF-XGHJK")]
    public void Parse_ReturnsValidationError_WhenLengthIsNot8(string input)
    {
        // Act
        var result = UserCode.Parse(input);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("  - - ")]
    public void Parse_ReturnsValidationError_WhenInputIsEmpty(string? input)
    {
        // Act
        var result = UserCode.Parse(input);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [TestCase("BCDF-GHJ0")]
    [TestCase("BCDF-GHJY")]
    [TestCase("BCDF\tGHJK")]
    [TestCase("BCDF-GHJK\n")]
    [TestCase("BCDF\u00a0GHJK")]
    [TestCase("BCDF\u2010GHJK")]
    [TestCase("BCDF\u202eGHJK")]
    [TestCase("BCDF-GHJ\u041a")]
    [TestCase("BCDF-GHJ\u017f")]
    public void Parse_ReturnsValidationError_WhenInputHasAnUnsupportedCharacter(string input)
    {
        // Act
        var result = UserCode.Parse(input);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [TestCase("BCDFGHJK", "BCDF-GHJK")]
    [TestCase("LMNPQRST", "LMNP-QRST")]
    [TestCase("VWXZVWXZ", "VWXZ-VWXZ")]
    public void From_ReturnsCode_WhenCharactersAreCanonical(string input, string display)
    {
        // Act
        var code = UserCode.From(input);

        // Assert
        code.Value.ShouldBe(input);
        code.Display.ShouldBe(display);
    }

    [TestCase("")]
    [TestCase("BCDFGHJ")]
    [TestCase("BCDFGHJKL")]
    [TestCase("BCDFGHJA")]
    [TestCase("bcdfghjk")]
    [TestCase("BCDF-HJK")]
    public void From_ThrowsArgumentException_WhenCharactersCannotFormCanonicalCode(string input)
    {
        // Act / Assert
        Should.Throw<ArgumentException>(() => UserCode.From(input));
    }

    [Test]
    public void ToString_DoesNotDiscloseCode_WhenUserCodeIsValid()
    {
        // Arrange
        var code = UserCode.From("BCDFGHJK");

        // Act
        var text = code.ToString();

        // Assert
        text.ShouldNotContain("BCDFGHJK");
        text.ShouldNotContain("BCDF-GHJK");
    }
}
