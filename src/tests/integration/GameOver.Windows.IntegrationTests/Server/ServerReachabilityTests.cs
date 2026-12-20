using GameOver.Windows.Application.Server;
using GameOver.Windows.Infrastructure.Http;
using GameOver.Windows.Infrastructure.Server;
using GameOver.Windows.IntegrationTests.Http;

namespace GameOver.Windows.IntegrationTests.Server;

public class ServerReachabilityTests
{
    [Test]
    public async Task Check_SendsHealthLiveRequest_WhenCalled()
    {
        // Arrange
        var client = new FakeApiClient(new ApiReplied(200));
        var sut = new ServerReachability(client, TimeProvider.System);

        // Act
        await sut.Check(Token);

        // Assert
        var request = client.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.ShouldBe(new Uri("health/live", UriKind.Relative));
        request.Operation.ShouldBe("server.health.live");
    }

    [TestCase(200)]
    [TestCase(299)]
    public async Task Check_ReturnsReachable_WhenServerRepliesWithSuccessStatus(int statusCode)
    {
        // Arrange
        var sut = new ServerReachability(new FakeApiClient(new ApiReplied(statusCode)), TimeProvider.System);

        // Act
        var result = await sut.Check(Token);

        // Assert
        result.Value.ShouldBeOfType<ServerReachable>().StatusCode.ShouldBe(statusCode);
    }

    [TestCase(199)]
    [TestCase(302)]
    [TestCase(503)]
    public async Task Check_ReturnsUnexpectedStatus_WhenServerRepliesWithOtherStatus(int statusCode)
    {
        // Arrange
        var sut = new ServerReachability(new FakeApiClient(new ApiReplied(statusCode)), TimeProvider.System);

        // Act
        var result = await sut.Check(Token);

        // Assert
        result.Value.ShouldBe(new ServerUnreachable(ServerUnreachableReason.UnexpectedStatus, statusCode));
    }

    [Test]
    public async Task Check_ReturnsConnectionFailed_WhenServerConnectionFailed()
    {
        // Arrange
        var client = new FakeApiClient(new ApiUnavailable(ApiUnavailableReason.ConnectionFailed));
        var sut = new ServerReachability(client, TimeProvider.System);

        // Act
        var result = await sut.Check(Token);

        // Assert
        result.Value.ShouldBe(new ServerUnreachable(ServerUnreachableReason.ConnectionFailed, null));
    }

    [Test]
    public async Task Check_ReturnsTimeout_WhenServerTimedOut()
    {
        // Arrange
        var client = new FakeApiClient(new ApiUnavailable(ApiUnavailableReason.Timeout));
        var sut = new ServerReachability(client, TimeProvider.System);

        // Act
        var result = await sut.Check(Token);

        // Assert
        result.Value.ShouldBe(new ServerUnreachable(ServerUnreachableReason.Timeout, null));
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;
}
