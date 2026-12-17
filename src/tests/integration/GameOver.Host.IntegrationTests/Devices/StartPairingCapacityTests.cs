using System.Net;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class StartPairingCapacityTests
{
    [Test]
    public async Task PostPairingRequests_ReturnsServiceUnavailable_WhenPendingReachesMaximum()
    {
        // Arrange
        const string Network = "192.0.2.40";
        await using var host = await PairingTestHost.Create(maxPending: "2");
        using var first = await host.Start(Network);
        using var second = await host.Start(Network);
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Act
        using var rejected = await host.Start(Network);

        // Assert
        rejected.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        rejected.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldBe(TimeSpan.FromSeconds(60));
        var count = await host.CountPairings();
        count.ShouldBe(2);
    }
}
