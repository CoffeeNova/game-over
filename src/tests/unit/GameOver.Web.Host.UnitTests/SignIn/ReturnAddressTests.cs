using GameOver.Web.Host.SignIn;

namespace GameOver.Web.Host.UnitTests.SignIn;

public sealed class ReturnAddressTests
{
    [TestCase(null)]
    [TestCase("")]
    [TestCase("family")]
    [TestCase("~/family")]
    [TestCase("https://evil.test")]
    [TestCase("//evil.test")]
    [TestCase("/\\evil.test")]
    [TestCase("\\\\evil.test")]
    [TestCase("/a\n")]
    [TestCase("/\t/evil.test")]
    public void Normalize_ReturnsRoot_WhenAddressIsNotLocal(string? address)
    {
        // Act
        var result = ReturnAddress.Normalize(address);

        // Assert
        result.ShouldBe("/");
    }

    [TestCase("/")]
    [TestCase("/family?tab=1#x")]
    [TestCase("/family?name=%D0%90")]
    public void Normalize_ReturnsAddress_WhenItIsLocal(string address)
    {
        // Act
        var result = ReturnAddress.Normalize(address);

        // Assert
        result.ShouldBe(address);
    }

    [Test]
    public void Normalize_EncodesCharacters_WhenAddressIsNotAscii()
    {
        // Act
        var result = ReturnAddress.Normalize("/family?name=Аня&x=1");

        // Assert
        result.ShouldBe("/family?name=%D0%90%D0%BD%D1%8F&x=1");
    }
}
