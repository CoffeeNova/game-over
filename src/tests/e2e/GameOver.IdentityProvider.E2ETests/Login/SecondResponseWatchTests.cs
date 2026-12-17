using Microsoft.Playwright;

namespace GameOver.IdentityProvider.E2ETests.Login;

public sealed class SecondResponseWatchTests
{
    [Test]
    public async Task Wait_ReturnsTrue_WhenSecondMatchingResponseArrived()
    {
        // Arrange
        var page = Substitute.For<IPage>();
        using var watch = new SecondResponseWatch(page, _ => true);
        var response = Substitute.For<IResponse>();
        page.Response += Raise.Event<EventHandler<IResponse>>(page, response);
        page.Response += Raise.Event<EventHandler<IResponse>>(page, response);

        // Act
        var arrived = await watch.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);

        // Assert
        arrived.ShouldBeTrue();
    }

    [Test]
    public async Task Wait_ReturnsFalse_WhenOnlyOneMatchingResponseArrived()
    {
        // Arrange
        var page = Substitute.For<IPage>();
        using var watch = new SecondResponseWatch(page, response =>
            response.Url.EndsWith("/set", StringComparison.Ordinal)
        );
        var matching = Substitute.For<IResponse>();
        matching.Url.Returns("http://localhost/set");
        var other = Substitute.For<IResponse>();
        other.Url.Returns("http://localhost/other");
        page.Response += Raise.Event<EventHandler<IResponse>>(page, matching);
        page.Response += Raise.Event<EventHandler<IResponse>>(page, other);

        // Act
        var arrived = await watch.Wait(TimeSpan.FromMilliseconds(50), CancellationToken.None);

        // Assert
        arrived.ShouldBeFalse();
    }
}
