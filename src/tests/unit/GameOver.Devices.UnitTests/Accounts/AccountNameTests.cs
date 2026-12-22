using GameOver.Devices.Domain.Accounts;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class AccountNameTests
{
    private const string Fox = "\U0001F98A";
    private const string CyrillicName = "\u041C\u0430\u0448\u0430 " + Fox;

    [TestCase(" Masha ", "Masha")]
    [TestCase("Ma\u202Esha", "Masha")]
    [TestCase("Ma\u200Bsha", "Masha")]
    [TestCase("Ma\0sha", "Masha")]
    [TestCase("Ma\u2028sha", "Masha")]
    [TestCase(CyrillicName, CyrillicName)]
    [TestCase(null, null)]
    [TestCase("", null)]
    [TestCase("\u200B ", null)]
    public void Clean_ReturnsReadableName_WhenNameVaries(string? name, string? expected)
    {
        // Act
        var result = AccountName.Clean(name);

        // Assert
        result.ShouldBe(expected);
    }

    // Not a test case argument: a lone surrogate does not survive the attribute encoding.
    [Test]
    public void Clean_ReturnsReadableName_WhenNameHasLoneSurrogate()
    {
        // Arrange
        var name = "Ma" + (char)0xD800 + "sha";

        // Act
        var result = AccountName.Clean(name);

        // Assert
        result.ShouldBe("Masha");
    }

    [Test]
    public void Clean_CutsWithoutSplittingCharacter_WhenNameIsTooLong()
    {
        // Arrange
        var longest = new string('a', 256);
        var shorter = new string('a', 255);

        // Act
        var surrogatePair = AccountName.Clean(shorter + Fox);
        var tooLong = AccountName.Clean(longest + "a");
        var trailingSpace = AccountName.Clean(shorter + " b");

        // Assert
        surrogatePair.ShouldBe(shorter);
        tooLong.ShouldBe(longest);
        trailingSpace.ShouldBe(shorter);
    }
}
