using GameOver.Families.Domain.Families;

namespace GameOver.Families.UnitTests.Families;

[TestFixture]
public sealed class FamilyTimeZoneTests
{
    [TestCase("Europe/Berlin", "Europe/Berlin")]
    [TestCase("Etc/UTC", "Etc/UTC")]
    [TestCase("America/Argentina/Buenos_Aires", "America/Argentina/Buenos_Aires")]
    [TestCase("europe/berlin", "Europe/Berlin")]
    [TestCase("US/Pacific", "US/Pacific")]
    [TestCase("Asia/Calcutta", "Asia/Calcutta")]
    public void TryNormalize_ReturnsCanonicalId_WhenIdIsIana(string id, string canonical)
    {
        // Act
        var result = FamilyTimeZone.TryNormalize(id, out var normalized);

        // Assert
        result.ShouldBeTrue();
        normalized.ShouldBe(canonical);
    }

    [TestCase("Not/AZone")]
    [TestCase("Pacific Standard Time")]
    [TestCase("")]
    public void TryNormalize_ReturnsFalse_WhenIdIsNotIana(string id)
    {
        // Act
        var result = FamilyTimeZone.TryNormalize(id, out _);

        // Assert
        result.ShouldBeFalse();
    }
}
