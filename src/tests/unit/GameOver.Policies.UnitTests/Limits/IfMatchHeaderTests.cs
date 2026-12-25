using GameOver.Policies.Api.Limits;

namespace GameOver.Policies.UnitTests.Limits;

public sealed class IfMatchHeaderTests
{
    [Test]
    public void Parse_ReturnsTag_WhenOneStrongTagIsSent()
    {
        // Act
        var result = IfMatchHeader.Parse("\"1.abc\"");

        // Assert
        result.Value.ShouldBeOfType<ExpectedTags>().Tags.ShouldBe(["1.abc"]);
    }

    [Test]
    public void Parse_ReturnsEveryTag_WhenTwoTagsAreSent()
    {
        // Act
        var result = IfMatchHeader.Parse("\"1.abc\", \"2.def\"");

        // Assert
        result.Value.ShouldBeOfType<ExpectedTags>().Tags.ShouldBe(["1.abc", "2.def"]);
    }

    [Test]
    public void Parse_LeavesOutTag_WhenItIsWeak()
    {
        // Act
        var result = IfMatchHeader.Parse("W/\"1.abc\"");

        // Assert
        result.Value.ShouldBeOfType<ExpectedTags>().Tags.ShouldBeEmpty();
    }

    [Test]
    public void Parse_ReturnsMissing_WhenHeaderIsAbsent()
    {
        // Act
        var result = IfMatchHeader.Parse(null);

        // Assert
        result.Value.ShouldBeOfType<MissingIfMatchError>();
    }

    [TestCase("")]
    [TestCase("*")]
    [TestCase("5")]
    [TestCase("\"5")]
    [TestCase("\"5\", *")]
    public void Parse_ReturnsInvalid_WhenHeaderIsNotAListOfTags(string value)
    {
        // Act
        var result = IfMatchHeader.Parse(value);

        // Assert
        result.Value.ShouldBeOfType<InvalidIfMatchError>();
    }
}
