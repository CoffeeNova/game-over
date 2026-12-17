using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace GameOver.Host.IntegrationTests.Devices;

public sealed class PairingStatusGlobalQueueTests
{
    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    [Test]
    public async Task GetPairingRequest_PreservesExistingGlobalQueue_WhenPermitIsUnavailable()
    {
        // Arrange
        await using var shared = PartitionedRateLimiter.Create<HttpContext, int>(_ => SharedPartition());
        await using var host = await PairingTestHost.CreateWithGlobalLimiter(shared);
        var path = $"{PairingTestHost.Requests}/{Guid.NewGuid()}";

        // Act
        await CancelQueuedPoll(host.Client, shared, path);
        using var response = await CompleteQueuedPoll(host.Client, shared, path);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static RateLimitPartition<int> SharedPartition() =>
        RateLimitPartition.GetConcurrencyLimiter(0, _ => new ConcurrencyLimiterOptions
        {
            PermitLimit = 1,
            QueueLimit = 1,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        });

    private static async Task CancelQueuedPoll(
        HttpClient client,
        PartitionedRateLimiter<HttpContext> shared,
        string path
    )
    {
        using var held = shared.AttemptAcquire(new DefaultHttpContext());
        held.IsAcquired.ShouldBeTrue();
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        var poll = client.GetAsync(path, canceled.Token);
        await WaitForQueue(shared, 1);
        await canceled.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => poll);
        await WaitForQueue(shared, 0);
    }

    private static async Task<HttpResponseMessage> CompleteQueuedPoll(
        HttpClient client,
        PartitionedRateLimiter<HttpContext> shared,
        string path
    )
    {
        Task<HttpResponseMessage> poll;
        using (var held = shared.AttemptAcquire(new DefaultHttpContext()))
        {
            held.IsAcquired.ShouldBeTrue();
            poll = client.GetAsync(path, Cancellation);
            await WaitForQueue(shared, 1);
        }

        return await poll;
    }

    private static async Task WaitForQueue(PartitionedRateLimiter<HttpContext> shared, long queued)
    {
        var resource = new DefaultHttpContext();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (shared.GetStatistics(resource)?.CurrentQueuedCount != queued)
            await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
    }
}
