using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class PairingStatusSharedGlobalLimitTests
{
    private const string Health = "/health/live";
    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task GetHealth_RetainsSharedGlobalPermit_WhenPairingLimitRejects()
    {
        // Arrange
        await using var shared = PartitionedRateLimiter.Create<HttpContext, int>(_ => SharedPartition());
        await using var host = await PairingTestHost.CreateWithGlobalLimiter(shared);
        var pairing = await Start(host);
        await UsePairingQuota(host, pairing);

        // Act
        using var rejectedPoll = await host.Client.GetAsync(pairing, Cancellation);
        using var lastSharedPermit = await host.Client.GetAsync(Health, Cancellation);
        using var rejectedHealth = await host.Client.GetAsync(Health, Cancellation);

        // Assert
        AssertRateLimit(rejectedPoll);
        lastSharedPermit.StatusCode.ShouldBe(HttpStatusCode.OK, "Request 33 should have the final shared permit.");
        AssertRateLimit(rejectedHealth);
        using var rejectedOtherPoll = await host.Client.GetAsync(
            $"{PairingTestHost.Requests}/{Guid.NewGuid()}",
            Cancellation
        );
        AssertRateLimit(rejectedOtherPoll);
    }

    private static RateLimitPartition<int> SharedPartition() =>
        RateLimitPartition.GetFixedWindowLimiter(0, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 33,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });

    private static async Task<string> Start(PairingTestHost host)
    {
        using var response = await host.Start("192.0.2.47");
        var body = await StartPairingTests.ReadBody(response);
        var pairing = body["pairingId"]!.GetValue<Guid>();
        return $"{PairingTestHost.Requests}/{pairing}";
    }

    private static async Task UsePairingQuota(PairingTestHost host, string path)
    {
        for (var index = 0; index < 30; index++)
        {
            using var response = await host.Client.GetAsync(path, Cancellation);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    private static void AssertRateLimit(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldNotBeNull().ShouldBeGreaterThan(TimeSpan.Zero);
    }
}
