using GameOver.Identity.Application.Accounts;

namespace GameOver.Identity.UnitTests.Accounts;

public class EmailNormalizerTests
{
    [Test]
    public void Normalize_TrimsAndLowercases_WhenEmailHasSpacesAndCapitals()
    {
        // Act
        var normalized = EmailNormalizer.Normalize(" Parent+Kids@Example.COM ");

        // Assert
        normalized.ShouldBe("parent+kids@example.com");
    }
}
