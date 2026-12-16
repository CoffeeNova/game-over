using System.Net;

namespace GameOver.Host.IntegrationTests.RateLimiting;

[TestFixture]
public sealed class RateLimitRejectionTests
{
    [Test]
    public async Task GetLimited_ReturnsTooManyRequestsWithRetryAfter_WhenNetworkExceedsLimit()
    {
        // Arrange
        using var host = new RateLimitTestHost();
        host.Client.DefaultRequestHeaders.Add(RateLimitTestHost.RemoteAddressHeader, "198.51.100.1");
        for (var i = 0; i < 3; i++)
        {
            using var accepted = await host.Client.GetAsync(RateLimitTestHost.Path);
            accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // Act
        using var rejected = await host.Client.GetAsync(RateLimitTestHost.Path);

        // Assert
        rejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        rejected.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldNotBeNull().ShouldBeGreaterThan(TimeSpan.Zero);
    }

    [Test]
    public async Task GetLimited_ReturnsOk_WhenOtherNetworkCalls()
    {
        // Arrange
        using var host = new RateLimitTestHost();
        host.Client.DefaultRequestHeaders.Add(RateLimitTestHost.RemoteAddressHeader, "198.51.100.1");
        for (var i = 0; i < 3; i++)
        {
            using var accepted = await host.Client.GetAsync(RateLimitTestHost.Path);
            accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, RateLimitTestHost.Path);
        request.Headers.Add(RateLimitTestHost.RemoteAddressHeader, "198.51.100.2");

        // Act
        using var response = await host.Client.SendAsync(request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
