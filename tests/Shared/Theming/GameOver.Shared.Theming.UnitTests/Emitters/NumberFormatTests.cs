using GameOver.Shared.Theming.Emitters;

namespace GameOver.Shared.Theming.UnitTests.Emitters;

internal sealed class NumberFormatTests
{
    [TestCase(-0.0004)]
    [TestCase(0.0004)]
    [TestCase(-0.0)]
    public void Format_ReturnsZero_WhenValueRoundsToZero(double value)
    {
        // Act
        var text = NumberFormat.Format(value);

        // Assert
        text.ShouldBe("0");
    }

    [TestCase(1.23456, "1.235")]
    [TestCase(-2.5, "-2.5")]
    [TestCase(8, "8")]
    public void Format_KeepsUpToThreeDecimals_WhenValueIsNotZero(double value, string expected)
    {
        // Act
        var text = NumberFormat.Format(value);

        // Assert
        text.ShouldBe(expected);
    }
}
