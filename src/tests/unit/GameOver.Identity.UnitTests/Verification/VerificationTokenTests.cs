using GameOver.Identity.Domain.Verification;

namespace GameOver.Identity.UnitTests.Verification;

public class VerificationTokenTests
{
    [Test]
    public void New_ReturnsUrlSafe43CharacterValue()
    {
        // Act
        var token = VerificationToken.New();

        // Assert
        token.Value.Length.ShouldBe(43);
        token.Value.ShouldMatch("^[A-Za-z0-9_-]{43}$");
    }

    [Test]
    public void New_ReturnsDifferentValues()
    {
        // Act
        var first = VerificationToken.New();
        var second = VerificationToken.New();

        // Assert
        first.Value.ShouldNotBe(second.Value);
        first.Hash.ShouldNotBe(second.Hash);
    }

    [Test]
    public void New_HashMatchesHashOfValue()
    {
        // Act
        var token = VerificationToken.New();

        // Assert
        token.Hash.ShouldBe(VerificationToken.HashOf(token.Value));
    }

    [Test]
    public void HashOf_IsStableLowerHex64()
    {
        // Act
        var hash = VerificationToken.HashOf("abc");

        // Assert
        hash.ShouldBe("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        VerificationToken.HashOf("abc").ShouldBe(hash);
    }

    [Test]
    public void ToString_HidesValueAndHash()
    {
        // Arrange
        var token = new VerificationToken("secret-value", "secret-hash");

        // Act
        var text = token.ToString();

        // Assert
        text.ShouldBe(nameof(VerificationToken));
    }
}
