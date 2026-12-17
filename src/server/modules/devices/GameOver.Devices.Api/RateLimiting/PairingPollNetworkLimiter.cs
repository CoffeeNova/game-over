using System.Threading.RateLimiting;
using GameOver.BuildingBlocks.Api.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace GameOver.Devices.Api.RateLimiting;

internal sealed class PairingPollNetworkLimiter : PartitionedRateLimiter<HttpContext>
{
    private readonly PartitionedRateLimiter<HttpContext> _limiter;
    private const int NetworkPermitLimit = 600;

    public PairingPollNetworkLimiter() => _limiter = PartitionedRateLimiter.Create<HttpContext, string>(GetPartition);

    public override RateLimiterStatistics? GetStatistics(HttpContext resource) => _limiter.GetStatistics(resource);

    protected override RateLimitLease AttemptAcquireCore(HttpContext resource, int permitCount) =>
        RememberPermit(resource, _limiter.AttemptAcquire(resource, permitCount), permitCount);

    protected override async ValueTask<RateLimitLease> AcquireAsyncCore(
        HttpContext resource,
        int permitCount,
        CancellationToken cancellationToken
    )
    {
        var lease = await _limiter.AcquireAsync(resource, permitCount, cancellationToken);
        return RememberPermit(resource, lease, permitCount);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _limiter.Dispose();
        base.Dispose(disposing);
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        await _limiter.DisposeAsync();
        await base.DisposeAsyncCore();
    }

    private RateLimitPartition<string> GetPartition(HttpContext context) =>
        DeviceRateLimits.IsPairingPoll(context) && !context.Items.ContainsKey(this)
            ? RateLimitPartition.GetFixedWindowLimiter(ClientNetwork.Of(context.Connection.RemoteIpAddress), _ =>
                DeviceRateLimits.PollWindow(NetworkPermitLimit)
            )
            : RateLimitPartition.GetNoLimiter(string.Empty);

    private RateLimitLease RememberPermit(HttpContext context, RateLimitLease lease, int permitCount)
    {
        // The middleware retries the chain asynchronously after a rejection. A fixed-window debit is not refunded.
        if (lease.IsAcquired && permitCount > 0 && DeviceRateLimits.IsPairingPoll(context))
            context.Items[this] = true;

        return lease;
    }
}
