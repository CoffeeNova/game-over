using GameOver.Families.Domain.Families;

namespace GameOver.Families.UnitTests.Families;

[TestFixture]
public sealed class FamilyTimeZoneTests
{
    [TestCase("Europe/Berlin")]
    [TestCase("Etc/UTC")]
    [TestCase("America/Argentina/Buenos_Aires")]
    public void IsValid_ReturnsTrue_WhenIdIsIana(string id)
    {
        // Act
        var result = FamilyTimeZone.IsValid(id);

        // Assert
        result.ShouldBeTrue();
    }

    [TestCase("Not/AZone")]
    [TestCase("Pacific Standard Time")]
    [TestCase("")]
    public void IsValid_ReturnsFalse_WhenIdIsNotIana(string id)
    {
        // Act
        var result = FamilyTimeZone.IsValid(id);

        // Assert
        result.ShouldBeFalse();
    }
}
