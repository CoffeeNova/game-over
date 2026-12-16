using System.Net;

namespace GameOver.Host.IntegrationTests.RateLimiting;

[TestFixture]
public sealed class RateLimitRejectionTests
{
    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task GetLimited_ReturnsTooManyRequestsWithRetryAfter_WhenNetworkExceedsLimit()
    {
        // Arrange
        await using var host = new RateLimitTestHost();
        host.Client.DefaultRequestHeaders.Add(RateLimitTestHost.RemoteAddressHeader, "198.51.100.1");
        for (var i = 0; i < 3; i++)
        {
            using var accepted = await host.Client.GetAsync(RateLimitTestHost.Path, CancellationToken);
            accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // Act
        using var rejected = await host.Client.GetAsync(RateLimitTestHost.Path, CancellationToken);

        // Assert
        rejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        rejected.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldNotBeNull().ShouldBeGreaterThan(TimeSpan.Zero);
    }

    [Test]
    public async Task GetLimited_ReturnsOk_WhenOtherNetworkCalls()
    {
        // Arrange
        await using var host = new RateLimitTestHost();
        host.Client.DefaultRequestHeaders.Add(RateLimitTestHost.RemoteAddressHeader, "198.51.100.1");
        for (var i = 0; i < 3; i++)
        {
            using var accepted = await host.Client.GetAsync(RateLimitTestHost.Path, CancellationToken);
            accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, RateLimitTestHost.Path);
        request.Headers.Add(RateLimitTestHost.RemoteAddressHeader, "198.51.100.2");

        // Act
        using var response = await host.Client.SendAsync(request, CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
