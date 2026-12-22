using GameOver.Devices.Domain.Accounts;

namespace GameOver.Devices.UnitTests.Accounts;

public sealed class AccountSidTests
{
    [TestCase("S-1-5-21-1004336348-1177238915-682003330-1001")]
    [TestCase("S-1-12-1-1-2-3-4294967295")]
    public void IsValid_ReturnsTrue_WhenSidIsUserAccount(string sid)
    {
        // Act
        var result = AccountSid.IsValid(sid);

        // Assert
        result.ShouldBeTrue();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("S-1-5-18")]
    [TestCase("S-1-5-32-544")]
    [TestCase("S-1-5-80-1-2-3-4")]
    [TestCase("S-1-5-21-1-2-3")]
    [TestCase("S-1-5-21-1-2-3-4-5")]
    [TestCase("S-1-5-21-01-2-3-1001")]
    [TestCase("S-1-5-21-1-2-3-4294967296")]
    [TestCase("S-1-5-21-1-2-3-1001\n")]
    [TestCase("s-1-5-21-1-2-3-1001")]
    [TestCase("S-1-5-21-\u0661-2-3-1001")]
    public void IsValid_ReturnsFalse_WhenSidIsNotUserAccount(string? sid)
    {
        // Act
        var result = AccountSid.IsValid(sid);

        // Assert
        result.ShouldBeFalse();
    }
}
