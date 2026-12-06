using GameOver.Identity.Application.Accounts.Passwords;

namespace GameOver.Identity.UnitTests.Accounts.Passwords;

public class PasswordPolicyTests
{
    private const string Email = "parent@example.com";

    [Test]
    public void Check_ReturnsTooShort_WhenSevenScalarValues()
    {
        // Act
        var codes = PasswordPolicy.Check("abcdef1", Email);

        // Assert
        codes.ShouldContain("PasswordTooShort");
    }

    [Test]
    public void Check_ReturnsEmpty_WhenEightScalarValuesWithLetterAndDigit()
    {
        // Act
        var codes = PasswordPolicy.Check("zqxwvu7k", Email);

        // Assert
        codes.ShouldBeEmpty();
    }

    [Test]
    public void Check_ReturnsEmpty_When128ScalarValues()
    {
        // Arrange
        var password = new string('z', 127) + "1";

        // Act
        var codes = PasswordPolicy.Check(password, Email);

        // Assert
        codes.ShouldBeEmpty();
    }

    [Test]
    public void Check_ReturnsTooLong_When129ScalarValues()
    {
        // Arrange
        var password = new string('z', 128) + "1";

        // Act
        var codes = PasswordPolicy.Check(password, Email);

        // Assert
        codes.ShouldBe(["PasswordTooLong"]);
    }

    // The first input is 9 scalar values (16 UTF-16 units), the second 5 scalar values (8 UTF-16 units).
    [TestCase("😀😀😀😀😀😀😀a1", new string[0])]
    [TestCase("😀😀😀1a", new[] { "PasswordTooShort" })]
    public void Check_CountsScalarValues_WhenPasswordHasSurrogatePairs(string password, string[] expected)
    {
        // Act
        var codes = PasswordPolicy.Check(password, Email);

        // Assert
        codes.ShouldBe(expected);
    }

    [Test]
    public void Check_ReturnsNeedsLetterAndDigit_WhenFourteenLettersOnly()
    {
        // Act
        var codes = PasswordPolicy.Check("zqxwvukjhgfdsm", Email);

        // Assert
        codes.ShouldBe(["PasswordNeedsLetterAndDigit"]);
    }

    [Test]
    public void Check_ReturnsNeedsLetterAndDigit_WhenFourteenDigitsOnly()
    {
        // Act
        var codes = PasswordPolicy.Check("58203917465028", Email);

        // Assert
        codes.ShouldBe(["PasswordNeedsLetterAndDigit"]);
    }

    [Test]
    public void Check_ReturnsEmpty_WhenFourteenWithCyrillicLetterAndDigit()
    {
        // Act
        var codes = PasswordPolicy.Check("парольдача2024", Email);

        // Assert
        codes.ShouldBeEmpty();
    }

    [Test]
    public void Check_ReturnsEmpty_WhenFifteenLettersOnly()
    {
        // Act
        var codes = PasswordPolicy.Check("correcthorsebat", Email);

        // Assert
        codes.ShouldBeEmpty();
    }

    [Test]
    public void Check_ReturnsEqualsEmail_WhenPasswordIsEmailInOtherCase()
    {
        // Act
        var codes = PasswordPolicy.Check(" Parent@Example.com ", Email);

        // Assert
        codes.ShouldContain("PasswordEqualsEmail");
    }

    [TestCase("PASSWORD123")]
    [TestCase("password123")]
    [TestCase("Qwerty123")]
    public void Check_ReturnsTooCommon_WhenListedInAnyCase(string password)
    {
        // Act
        var codes = PasswordPolicy.Check(password, Email);

        // Assert
        codes.ShouldBe(["PasswordTooCommon"]);
    }

    [TestCase("password")]
    [TestCase("12345678")]
    public void Check_ReturnsTooCommon_WhenListedWithoutLetterAndDigit(string password)
    {
        // Act
        var codes = PasswordPolicy.Check(password, Email);

        // Assert
        codes.ShouldContain("PasswordTooCommon");
    }

    [Test]
    public void Check_ReturnsAllCodes_WhenSeveralRulesFail()
    {
        // Act
        var codes = PasswordPolicy.Check("password", "password");

        // Assert
        codes.ShouldBe(["PasswordNeedsLetterAndDigit", "PasswordEqualsEmail", "PasswordTooCommon"], ignoreOrder: true);
    }

    [Test]
    public void Contains_ReturnsFalse_WhenTextIsCommentLineOfList()
    {
        // Act
        var contains = CommonPasswords.Contains("# License: MIT, Copyright (c) 2018 Daniel Miessler");

        // Assert
        contains.ShouldBeFalse();
    }
}
