using GameOver.Policies.Application.Limits;

namespace GameOver.Policies.UnitTests.Limits;

public sealed class PolicyTagTests
{
    private static readonly Guid _first = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid _second = new("00000000-0000-0000-0000-000000000002");

    [Test]
    public void For_ReturnsVersionAndHash_WhenDevicesAreGiven()
    {
        // Act
        var tag = PolicyTag.For(5, [_first]);

        // Assert
        tag.ShouldBe("5.7ac1b8d7010bb6cd");
    }

    [Test]
    public void For_ReturnsSameTag_WhenOrderDiffers()
    {
        // Act
        var tag = PolicyTag.For(5, [_second, _first]);

        // Assert
        tag.ShouldBe(PolicyTag.For(5, [_first, _second]));
    }

    [Test]
    public void For_ReturnsOtherTag_WhenVersionOrDevicesDiffer()
    {
        // Act
        string[] tags =
        [
            PolicyTag.For(1, []),
            PolicyTag.For(2, []),
            PolicyTag.For(1, [_first]),
            PolicyTag.For(1, [_second]),
            PolicyTag.For(1, [_first, _second]),
        ];

        // Assert
        tags.ShouldBeUnique();
    }
}
