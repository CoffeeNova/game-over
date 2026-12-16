using System.Net;
using GameOver.BuildingBlocks.Api.RateLimiting;

namespace GameOver.BuildingBlocks.UnitTests.RateLimiting;

[TestFixture]
public sealed class ClientNetworkTests
{
    [TestCase("203.0.113.7", "203.0.113.7")]
    [TestCase("::ffff:203.0.113.7", "203.0.113.7")]
    [TestCase("2001:db8:1:2::1", "2001:db8:1:2::/64")]
    [TestCase("2001:db8:1:2:ffff::9", "2001:db8:1:2::/64")]
    public void Of_ReturnsNetworkKey_WhenAddressIsPresent(string address, string expected)
    {
        // Act
        var result = ClientNetwork.Of(IPAddress.Parse(address));

        // Assert
        result.ShouldBe(expected);
    }

    [Test]
    public void Of_ReturnsDifferentKeys_WhenIpv6PrefixesDiffer()
    {
        // Arrange
        var first = IPAddress.Parse("2001:db8:1:2::1");
        var second = IPAddress.Parse("2001:db8:1:3::1");

        // Act
        var firstKey = ClientNetwork.Of(first);
        var secondKey = ClientNetwork.Of(second);

        // Assert
        firstKey.ShouldNotBe(secondKey);
    }

    [Test]
    public void Of_ReturnsNone_WhenAddressIsNull()
    {
        // Act
        var result = ClientNetwork.Of(null);

        // Assert
        result.ShouldBe("none");
    }
}
